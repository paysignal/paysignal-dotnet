namespace PaySignal.Tests.TestSupport;

/// <summary>A frozen copy's stamp, <c>frozen-copy.json</c>, as the copying scripts write it.</summary>
/// <param name="Source">Where the copy was made from, for a person to read.</param>
/// <param name="Commit">The source repo's commit it was made from, with <c>-dirty</c> after it when that had changes not committed.</param>
/// <param name="Sha256">The hash of the copy's content, <see cref="FrozenCopy.Hash"/>.</param>
internal sealed record FrozenCopyStamp(string Source, string Commit, string Sha256);
