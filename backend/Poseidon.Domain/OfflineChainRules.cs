namespace Poseidon.Domain;

// What a chained offline capture (PredecessorCommandId) stands on. Independent QA OFF-06 findings 1 and 2, applied to the
// risk assessment (OFF-06) and permit-to-work (OFF-05) offline namespaces.
// - OwnRead: the capture is judged against the server read it declares (BaseVersion). If the head moved since, it is a
//   MaterialConflict (never last-write-wins).
// - PredecessorCommitted: the capture was built on its predecessor's captured content and that predecessor is on the server;
//   its effective base is the predecessor's committed version.
// - PredecessorUnapplied: built on the predecessor's captured content, but that content never reached the server
//   (conflict / server retained): this capture conflicts too, with the predecessor's content as its base.
// A capture is treated as built on its predecessor ONLY when it declares the SHA-256 digest of the predecessor's signed body
// (which holds the predecessor's captured content) and that digest matches the digest recorded for the predecessor. A device
// that edited the server copy while an earlier change was still queued therefore conflicts instead of silently erasing the
// earlier change. A predecessor whose recorded server version is not newer than the capture's own read is already part of
// that read (for example an offline create committed long ago): it is ignored, so it never forces a false conflict.
public enum OfflineChainBase { OwnRead, PredecessorCommitted, PredecessorUnapplied }

public static class OfflineChainRules
{
    public static OfflineChainBase Base(bool predecessorCommitted, uint predecessorServerVersion, string predecessorDigest, string? declaredDigest, uint readBaseVersion)
    {
        if (predecessorServerVersion <= readBaseVersion) return OfflineChainBase.OwnRead;
        if (declaredDigest == null || !ValidDigest(declaredDigest) || !string.Equals(declaredDigest, predecessorDigest, StringComparison.Ordinal)) return OfflineChainBase.OwnRead;
        return predecessorCommitted ? OfflineChainBase.PredecessorCommitted : OfflineChainBase.PredecessorUnapplied;
    }

    // The request digest format of the offline replay (X-Offline-Hash): upper-case hexadecimal SHA-256.
    public static bool ValidDigest(string? value) => value is { Length: 64 } && value.All(c => c is >= '0' and <= '9' or >= 'A' and <= 'F');
}
