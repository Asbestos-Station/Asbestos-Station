## Merc currency. Rename the currency here (and in merc_cash.yml) without touching code.

asbestos-merc-currency-symbol = Mk
stack-merc-credit = {$amount ->
    [1] mark
    *[other] marks
}

## Exchange terminal

asbestos-exchange-title = Currency Exchange
asbestos-exchange-slot-name = spesos
asbestos-exchange-balance = Marks balance:
asbestos-exchange-rates = Buy: {$buyRate} spesos per Mk (left this shift: {$buyCap}). Sell: {$sellRate} spesos per Mk (left this shift: {$sellCap}).
asbestos-exchange-unlimited = unlimited
asbestos-exchange-buy-header = Spesos to marks
asbestos-exchange-inserted = Inserted:
asbestos-exchange-spesos = {$amount} spesos
asbestos-exchange-buy-preview = Pays {$spesos} spesos for {$merc}.
asbestos-exchange-buy-button = Exchange inserted spesos
asbestos-exchange-sell-header = Marks to spesos
asbestos-exchange-sell-placeholder = Marks to sell
asbestos-exchange-sell-preview = Sells {$merc} for {$spesos} spesos.
asbestos-exchange-sell-button = Sell

asbestos-exchange-bought = Exchanged {$spesos} spesos for {$merc}.
asbestos-exchange-sold = Exchanged {$merc} for {$spesos} spesos.

asbestos-exchange-disabled = Exchange is closed.
asbestos-exchange-no-account = No marks account found.
asbestos-exchange-wrong-cash = Only spesos are accepted.
asbestos-exchange-too-little = Not enough spesos inserted to buy a single mark.
asbestos-exchange-cap-reached = You have reached this shift's exchange limit.
asbestos-exchange-invalid-amount = Invalid amount.
asbestos-exchange-insufficient = Insufficient marks.
asbestos-exchange-denied = Transaction denied.

asbestos-pda-marks = Mk: [color=white]{ $marks }[/color]
asbestos-cargo-marks-pool = Marks from vending: [color=white]{ $marks }[/color]
asbestos-cargo-marks-payout = Pay out as spesos
asbestos-cargo-marks-paid = Paid { $amount } marks into the budget as spesos.

## Payroll

asbestos-payroll-paid = Payday! You received {$amount}.

## Security tickets

asbestos-ticket-paid-taxed = Ticket #{$number} paid. CentComm collects {$tax} of it as tax.
asbestos-ticket-no-account = No marks account found.
asbestos-ticket-insufficient = Insufficient marks: the fine is {$fine}, you have {$balance}.

# lobby
asbestos-lobby-balance = Balance: {$balance}
