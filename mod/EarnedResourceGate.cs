namespace BloonsAgent;

// Shared by independent ordinary resource actions. A native submission is never
// retried or released on a timeout, menu change, unknown result, or other owner.
internal static class EarnedResourceGate
{
    private static readonly object Sync = new();
    private static string? owner;

    internal static string? Owner
    {
        get { lock (Sync) return owner; }
    }

    internal static bool Clear => Owner == null;

    internal static bool TryAcquire(string candidate)
    {
        lock (Sync)
        {
            if (owner != null || candidate is not ("hero" or "knowledge" or "achievement" or "daily"))
                return false;
            owner = candidate;
            return true;
        }
    }

    internal static bool ReleaseVerified(string candidate, bool verified)
    {
        lock (Sync)
        {
            if (!verified || owner == null || owner != candidate)
                return false;
            owner = null;
            return true;
        }
    }
}
