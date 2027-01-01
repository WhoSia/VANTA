using Vanta.Core;

namespace Vanta.App;

// Explicit opt-in for the Fast verification tier. Full remains the default.
internal static class VerificationTierOptIn
{
    internal const string Flag="--verify-fast";

    internal static VerificationTier Tier{get;set;}=VerificationTier.Full;
}
