using Microsoft.AspNetCore.Authorization;

namespace Rask.Cqrs.Server.Tests;

public sealed record GetPublicStats : IQuery<int>;

public sealed record GetSecret(int Id) : IQuery<string>;

public sealed record DeleteThing(int Id) : ICommand;

public sealed record AdminPurge : ICommand;

public sealed record MembersOnly : ICommand;

public sealed record SignedInOnly : ICommand;

public sealed record Explodes : IQuery<int>;

public sealed record Refuses : ICommand;

public sealed record LooksForNothing : ICommand;

public sealed record Uploaded(string Note, IRaskFile File) : ICommand<string>;

public sealed record Export : IQuery<FileDownload>;

// No handler anywhere — so the endpoint must treat it exactly like a name it has never heard of.
public sealed record Unhandled : IQuery<int>;

[AllowAnonymous]
public sealed class GetPublicStatsHandler : IQueryHandler<GetPublicStats, int>
{
    public Task<int> Handle(GetPublicStats query) => Task.FromResult(7);
}

public sealed class GetSecretHandler : IQueryHandler<GetSecret, string>
{
    public Task<string> Handle(GetSecret query) =>
        Task.FromResult($"secret-{query.Id}");
}

public sealed class DeleteThingHandler : ICommandHandler<DeleteThing>
{
    public static int Deleted { get; set; }

    public Task Handle(DeleteThing command)
    {
        Deleted = command.Id;
        return Task.CompletedTask;
    }
}

[Authorize(Roles = "admin")]
public sealed class AdminPurgeHandler : ICommandHandler<AdminPurge>
{
    public Task Handle(AdminPurge command) => Task.CompletedTask;
}

[Authorize]
public sealed class SignedInOnlyHandler : ICommandHandler<SignedInOnly>
{
    public Task Handle(SignedInOnly command) => Task.CompletedTask;
}

[Authorize(Policy = "members")]
public sealed class MembersOnlyHandler : ICommandHandler<MembersOnly>
{
    public Task Handle(MembersOnly command) => Task.CompletedTask;
}

public sealed record StaffMembersOnly : ICommand;

[Authorize(Policy = "staff")]
[Authorize(Policy = "members")]
public sealed class StaffMembersOnlyHandler : ICommandHandler<StaffMembersOnly>
{
    public Task Handle(StaffMembersOnly command) => Task.CompletedTask;
}

public sealed record InheritsItsGuard : ICommand;

[Authorize(Roles = "admin")]
public abstract class AdminHandler;

public sealed class InheritsItsGuardHandler : AdminHandler, ICommandHandler<InheritsItsGuard>
{
    public Task Handle(InheritsItsGuard command) => Task.CompletedTask;
}

public sealed class ExplodesHandler : IQueryHandler<Explodes, int>
{
    public Task<int> Handle(Explodes query) =>
        throw new InvalidOperationException("connection string is Server=db;Password=hunter2");
}

public sealed class RefusesHandler : ICommandHandler<Refuses>
{
    public Task Handle(Refuses command) => throw new RefusedException("The invoice is already closed.");
}

public sealed class LooksForNothingHandler : ICommandHandler<LooksForNothing>
{
    public Task Handle(LooksForNothing command) => throw new NotFoundException("No such invoice: 42.");
}

public sealed class UploadedHandler : ICommandHandler<Uploaded, string>
{
    public async Task<string> Handle(Uploaded command)
    {
        using var reader = new StreamReader(command.File.OpenReadStream(command.File.Size, Current.Cancellation));
        return $"{command.Note}:{await reader.ReadToEndAsync(Current.Cancellation)}";
    }
}

public sealed class ExportHandler : IQueryHandler<Export, FileDownload>
{
    public Task<FileDownload> Handle(Export query) =>
        Task.FromResult(FileDownload.FromBytes("../../etc/passwd", "text/csv", "id,name\n1,a"u8.ToArray()));
}


// Eleven files deliberately: the part-name pairing is a string until it is parsed, and sorting those
// strings only starts mispairing at ten ("10" sorts before "2"). A two-file message cannot catch it.
public sealed record UploadMany(
    IRaskFile F0,
    IRaskFile F1,
    IRaskFile F2,
    IRaskFile F3,
    IRaskFile F4,
    IRaskFile F5,
    IRaskFile F6,
    IRaskFile F7,
    IRaskFile F8,
    IRaskFile F9,
    IRaskFile F10) : ICommand<string>;

public sealed class UploadManyHandler : ICommandHandler<UploadMany, string>
{
    public async Task<string> Handle(UploadMany command)
    {
        IRaskFile[] files =
        [
            command.F0, command.F1, command.F2, command.F3, command.F4, command.F5,
            command.F6, command.F7, command.F8, command.F9, command.F10,
        ];

        var contents = new List<string>(files.Length);
        foreach (var file in files)
        {
            using var reader = new StreamReader(file.OpenReadStream(file.Size, Current.Cancellation));
            contents.Add(await reader.ReadToEndAsync(Current.Cancellation));
        }

        return string.Join(",", contents);
    }
}

public sealed record SaveSlowly(int Id) : ICommand;

// A write held until the test lets it go, honouring the cancellation it runs under as a SaveChangesAsync does: only
// AbandonedRequestTests sends it.
public sealed class SaveSlowlyHandler : ICommandHandler<SaveSlowly>
{
    public static TaskCompletionSource Reached { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public static TaskCompletionSource Gate { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public static TaskCompletionSource<int> Saved { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public async Task Handle(SaveSlowly command)
    {
        Reached.TrySetResult();
        try
        {
            await Gate.Task.WaitAsync(Current.Cancellation);
            Saved.TrySetResult(command.Id);
        }
        catch (Exception ex)
        {
            Saved.TrySetException(ex);
            throw;
        }
    }
}
