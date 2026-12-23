using Content.Shared._NF.Bank;
using Content.Shared.Stacks;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;

namespace Content.Shared._Asbestos.Economy;

/// <summary>
/// the mercenary currency. It is deliberately separate from the station's spesos (<see cref="SpesoStack"/>):
/// Frontier code that defaulted to spesos is patched to point here, and the two only meet at exchange terminals
/// </summary>
public static class MercCurrency
{
    /// <summary>stack type of physical merc cash</summary>
    public static readonly ProtoId<StackPrototype> Stack = "MercCredit";

    /// <summary>entity spawned for physical merc cash</summary>
    public static readonly EntProtoId Cash = "MercCash";

    /// <summary>stack type of the station currency (spesos), used by exchange terminals</summary>
    public static readonly ProtoId<StackPrototype> SpesoStack = "Credit";

    /// <summary>
    /// formats an amount of merc currency, e.g. "1,500 Mk". The symbol comes from locale
    /// (<c>asbestos-merc-currency-symbol</c>) so it can be renamed without code changes
    /// </summary>
    public static string Format(int amount)
    {
        var symbol = IoCManager.Resolve<ILocalizationManager>().TryGetString("asbestos-merc-currency-symbol", out var s) ? s : "Mk";
        return BankSystemExtensions.ToCurrencyString(amount, symbolOverride: symbol,
            symbolLocation: BankSystemExtensions.CurrencySymbolLocation.Suffix);
    }
}
