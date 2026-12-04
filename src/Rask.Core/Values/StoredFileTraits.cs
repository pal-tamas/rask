namespace Rask.Values;

/// <summary>What a stored file's type says of how it is kept and handed back.</summary>
/// <param name="Public">Whether anyone with its link may fetch it (<see cref="PublicAttribute" />).</param>
/// <param name="Compressed">Whether its bytes are kept compressed (<see cref="CompressedAttribute" />).</param>
internal readonly record struct StoredFileTraits(bool Public, bool Compressed);
