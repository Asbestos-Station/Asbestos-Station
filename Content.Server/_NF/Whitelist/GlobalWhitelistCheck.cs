// Asbestos: Frontier tracks a "global whitelist" flag in a patched JobWhitelistManager that this fork doesn't have.
// Nothing in this fork gates content on it yet, so everyone counts as whitelisted.
using Content.Shared._NF.Whitelist;
using Robust.Shared.Network;

namespace Content.Server._NF.Whitelist;

public sealed class GlobalWhitelistCheck : IGlobalWhitelistCheck
{
    /// <inheritdoc/>
    public bool IsUserWhitelisted(NetUserId netUser)
    {
        return true;
    }
}
