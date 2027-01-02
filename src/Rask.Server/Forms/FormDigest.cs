using System.Buffers;
using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Rask.Core.Live;

namespace Rask.Server.Forms;

/// <summary>Makes a form's numbers: of what it is, and of that with the words around it.</summary>
/// <remarks>What a number is made of is gathered first and hashed in one go: handed over piece by piece, a page's words cost more than all the rest of reading its forms.</remarks>
internal sealed class FormDigest : IDisposable
{
    private const ulong FnvStart = 14695981039346656037;
    private const ulong FnvPrime = 1099511628211;

    private char[] _gathered = ArrayPool<char>.Shared.Rent(4096);
    private int _length;

    public void Dispose() => ArrayPool<char>.Shared.Return(_gathered);

    /// <summary>
    ///     A quick number of what <paramref name="form" /> is, for finding those that look alike: the same on every host. Somebody who writes the keys of a page could
    ///     make two meet, and has then only two forms that need the page's runtime.
    /// </summary>
    internal ulong QuickLook(FoundForm form, ReadOnlySpan<RenderFrame> frames)
    {
        Gather(form, frames);
        var number = FnvStart;
        foreach (var c in _gathered.AsSpan(0, _length))
        {
            number = (number ^ c) * FnvPrime;
        }

        return number;
    }

    /// <summary>What <paramref name="form" /> is: its model, the app's method, its own names and its fields', and the keys above it.</summary>
    internal UInt128 OfLook(FoundForm form, ReadOnlySpan<RenderFrame> frames)
    {
        Gather(form, frames);
        return Hashed();
    }

    /// <summary>The same with the words of the nearest part of the page that says more than <paramref name="form" /> does; its own where none does.</summary>
    internal UInt128 OfPlace(FoundForm form, ReadOnlySpan<RenderFrame> frames)
    {
        _length = 0;
        for (var bits = 96; bits >= 0; bits -= 32)
        {
            Say((int)(uint)(form.Look >> bits));
        }

        var of = Around(form, frames);
        var at = of + 1;
        var behind = frames.Behind(of);
        while (at < behind)
        {
            if (frames[at].Kind is RenderFrameKind.Text or RenderFrameKind.Raw)
            {
                Add(frames[at].Name);
            }

            at = Next(frames, at);
        }

        return Hashed();
    }

    private void Gather(FoundForm form, ReadOnlySpan<RenderFrame> frames)
    {
        _length = 0;
        Say(form.Over?.FullName);
        Say(form.Takes.DeclaringType?.FullName);
        Say(form.Takes.Name);
        Say(form.Takes.MetadataToken); // one of several of a name
        Say(form.Id);
        Say(form.Name);
        foreach (var name in form.Names)
        {
            Say(name);
        }

        foreach (var at in form.Above)
        {
            if (frames.Attribute(at, "data-rask-key") is { } key)
            {
                Say(key);
            }
        }
    }

    private static int Around(FoundForm form, ReadOnlySpan<RenderFrame> frames)
    {
        var inner = form.At;
        for (var i = form.Above.Length - 1; i >= 0 && frames[form.Above[i]].Name is not ("body" or "html"); i--)
        {
            var outer = form.Above[i];
            if (SaysMore(frames, outer, inner))
            {
                return outer;
            }

            inner = outer;
        }

        return form.At;
    }

    // Whether anything is said in the element at `outer` beside the one at `inner`.
    private static bool SaysMore(ReadOnlySpan<RenderFrame> frames, int outer, int inner)
    {
        var at = outer + 1;
        var behind = frames.Behind(outer);
        while (at < behind)
        {
            if (at == inner)
            {
                at = frames.Behind(at);
            }
            else if (frames[at].Kind is RenderFrameKind.Text or RenderFrameKind.Raw && frames[at].Name is { Length: > 0 })
            {
                return true;
            }
            else
            {
                at = Next(frames, at);
            }
        }

        return false;
    }

    private static int Next(ReadOnlySpan<RenderFrame> frames, int at) => frames[at].Kind == RenderFrameKind.Element && frames.ChangesByItself(at) ? frames.Behind(at) : at + 1;

    // Each part behind its length, so that no two lists of parts read the same.
    private void Say(string? part)
    {
        Say(part?.Length ?? -1);
        Add(part);
    }

    private void Say(int number) => Add([(char)(ushort)number, (char)(ushort)(number >> 16)]);

    private void Add(ReadOnlySpan<char> text)
    {
        if (_length + text.Length > _gathered.Length)
        {
            var larger = ArrayPool<char>.Shared.Rent(Math.Max(_length + text.Length, _gathered.Length * 2));
            _gathered.AsSpan(0, _length).CopyTo(larger);
            ArrayPool<char>.Shared.Return(_gathered);
            _gathered = larger;
        }

        text.CopyTo(_gathered.AsSpan(_length));
        _length += text.Length;
    }

    private UInt128 Hashed()
    {
        Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
        SHA256.HashData(MemoryMarshal.AsBytes(_gathered.AsSpan(0, _length)), hash);
        return BinaryPrimitives.ReadUInt128LittleEndian(hash);
    }
}
