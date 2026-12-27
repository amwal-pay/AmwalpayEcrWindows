# Changelog

Notable changes to `AmwalPay.Ecr`. The format is based on Keep a Changelog 1.1.0. A patch
release can add API or change behaviour (1.0.2 did both): pin an exact version and read
the entry before you upgrade.

## Unreleased

### Changed

- A sale says where the terminal shows its custom fields, and `customField` has a new
  wire format. Custom fields have not reached a terminal in the market, so there is no
  backward compatibility with the 1.0.5 form.
  - New enum `EcrPrintAt` { `CardScreen` = 1, `Receipt` = 2, `Both` = 3 }: under the
    amount on the card-reading screen only, on the receipt only, or both. One setting
    for all of a sale's fields.
  - New overloads on `EcrTerminal`, `EcrOpenedSession` and `EcrWebServiceTerminal`:
    `SaleAsync(amount, merchantReference, customFields, printAt, receiptTimeout, cancellationToken)`.
    The existing overloads are unchanged and send no `printAt`.
  - `EcrWebServiceSaleRequest.PrintAt` (init property), written by
    `EcrWebServiceRequestJson.Sale`.
  - `customField` is still a JSON string, signed like any other field, but its text is
    now an object with `printAt` first (a JSON integer, only when set) and then
    `fields`, the entries in list order, each exactly `label` and `value`:
    `"customField":"{\"printAt\":3,\"fields\":[{\"label\":\"Table\",\"value\":\"12\"},{\"label\":\"Branch\",\"value\":\"Muscat\"}]}"`.
    Null `printAt` leaves the key out, and the terminal shows the fields on the
    card-reading screen. No fields leaves `customField` out, whatever `printAt` says.
    The same on Wi-Fi, USB cable and Web Service.
  - Labels may now repeat. An undefined `printAt` (for example `(EcrPrintAt)7`)
    throws `ArgumentException` before anything is sent; the other rules are unchanged.
  - A terminal refuses the old object form, an entry with any other key, and a
    `printAt` that is not an integer from 1 to 3, with `ResponseCode` `30`.
  - The simulator has one "Custom fields shown on" selector.

## 1.0.5 (2026-12-13)

No existing member changed signature or was removed.

### Added

- `sale` accepts optional `customFields` (≤10 label/value pairs) sent as `customField`;
  printed on the POS receipt. New response code 30 (format error).
  - New type `EcrCustomField(label, value)` with `MaxFields` (10), `MaxLabelLength` (50)
    and `MaxValueLength` (250).
  - New overloads `SaleAsync(amount, merchantReference, customFields, cancellationToken)`
    on `EcrTerminal`, `EcrOpenedSession`, and `EcrWebServiceTerminal`. The existing
    `SaleAsync(amount, merchantReference, cancellationToken)` is unchanged.
  - `EcrWebServiceSaleRequest.CustomFields` (init property), written by
    `EcrWebServiceRequestJson.Sale`.
  - Wi-Fi, USB cable and Web Service. Sale only; not App to App. The value is a JSON
    string holding a JSON object in list order, e.g.
    `"customField":"{\"Table\":\"12\",\"Waiter\":\"Ali\"}"`, and is signed like any
    other field. Null or empty leaves the key out.
  - Checked before anything is sent; a broken rule throws `ArgumentException`, as an
    invalid merchant reference does: at most 10 fields; label 1 to 50 characters after
    trimming and unique; value at most 250 characters (empty allowed); no `&`, `=` or
    control characters in either. The label is trimmed; the value is sent as given.
  - A terminal that refuses the field answers `Declined` with `ResponseCode` `30`
    (format error). No transaction was started: correct the field and send a new sale.
- Sale, Void, Refund and Settlement accept an optional `receiptTimeout`: how many
  seconds the terminal keeps the result screen (approved, declined, or the settlement
  summary) up before it goes back to idle. Whole seconds, 1 to 60; null keeps the
  terminal's default of 15.
  - New static class `EcrReceiptTimeout` with `MinSeconds` (1), `MaxSeconds` (60) and
    `DefaultSeconds` (15).
  - New overloads on `EcrTerminal`, `EcrOpenedSession` and `EcrWebServiceTerminal`:
    `SaleAsync(amount, merchantReference, customFields, receiptTimeout, cancellationToken)`,
    `VoidAsync(..., merchantReference, receiptTimeout, cancellationToken)`,
    `RefundAsync(..., merchantReference, receiptTimeout, cancellationToken)` and
    `SettlementAsync(merchantReference, receiptTimeout, cancellationToken)`, plus
    `EcrTerminal.RunAsync(..., merchantReference, receiptTimeout, cancellationToken)`.
    The existing overloads are unchanged and send no value.
  - `ReceiptTimeout` (init property) on `EcrWebServiceSaleRequest`,
    `EcrWebServiceVoidRequest`, `EcrWebServiceRefundRequest` and
    `EcrWebServiceSettleRequest`.
  - Sent as a JSON number, e.g. `"receiptTimeout":30`, and signed like any other field.
    Over Web Service it is text, `"receiptTimeout":"30"`: the Hub's API takes a string.
    A value outside 1 to 60 throws `ArgumentOutOfRangeException` before anything is
    sent. A terminal that receives an invalid value answers `ResponseCode` `30`.
  - The sample till has a "Result screen (s)" box on Sale, Void and Refund.

## 1.0.4 (2026-11-18)

No existing member changed signature or was removed.

### Changed

- Web Service: `EcrEnvironment.PROD` now resolves to the current production Hub.
  SIT and UAT are unchanged, and the request paths are unchanged. Affected: a
  firewall or allowlist that still permits the previous production host. Action:
  allow the current production host.

## 1.0.3 (2026-10-29)

No existing member was removed. `EcrLink.UsbCable()` still compiles; it now carries `ComPort`.

### Changed

- **Action required.** `EcrTransactionType` gained `Settlement`. Affected: an exhaustive
  `switch` over the enum. Action: add a case. `RunAsync` rejects `Settlement` with
  `ArgumentException`, like `Inquiry`, `Receipt`, and `CloseReceipt`.
  `EcrTransactionTypes.MenuOptions` is unchanged.
- `EcrLink.UsbCable` carries `ComPort` (empty until a port is chosen). A cable session
  opens that COM port through `SerialEcrChannel`. The COM number can change the next
  time the cable is plugged in: store `SerialPortChoice.Selection` and open
  `SerialPortBinding.Port`. See
  [USB cable implementation](README.md#usb-cable-implementation).
- Plan and validation text says "Wi-Fi ECR" where 1.0.2 said "LAN ECR". `EcrLink.Lan`
  is unchanged.

### Added

- Settlement, which closes the current batch and prints the settlement receipt. Confirm
  with the cashier before calling: the close starts as soon as the request arrives. It
  uses the full response timeout, because a close can wait on pending reversals. Safe
  to repeat when the answer is lost: a batch that closed answers `NothingToSettle` the
  next time, and one that did not settles on the retry.
  - Wi-Fi / USB cable: `EcrTerminal.SettlementAsync(merchantReference)` sends
    `SETTLEMENT`.
  - Web Service: `EcrWebServiceTerminal.SettlementAsync(merchantReference)`.
  - Either transport: `EcrOpenedSession.SettlementAsync(merchantReference)`.
    `SupportsSettlement` is true on Wi-Fi, USB cable, and Web Service.
  - Result type `EcrSettlement` (`Settled`, `NothingToSettle`, `NotSettled`, `Failed`).
    Amounts on `Settled` are major units. `Totals` always has `SALE`, `REFUND`, `VOID`,
    `PRE_AUTH`, and `CAPTURE`, with a zero row where the terminal omitted one.
    `CloseReceiptAsync` puts the terminal's settlement summary away.
  - `EcrWebServiceSettleRequest` and `EcrWebServiceRequestJson.Settle`, for callers who
    build Hub requests themselves.
  - See [Settlement](README.md#settlement).
- USB cable as a Windows COM port ("MediaTek USB VCOM"), with the same
  framed messages and the Wi-Fi signing key. `SerialPorts.List` and `ListFor` list what
  is plugged in now. `SerialEcrChannel` opens that port for the call and leaves it
  closed between calls. `EcrSessions.Open` still requires `usbChannel` for a cable plan.
  Sale, void, refund, inquiry, e-receipt, close receipt, and settlement use the same
  session calls as Wi-Fi. `UsbAccessoryEcrChannel` is the alternate host path (WinUSB
  on Windows, libusb on macOS and Linux) for a terminal that speaks Android Open
  Accessory.
- Web Service reachability, separate from a sale. `EcrOpenedSession.CheckReachabilityAsync`
  and `EcrWebServiceTerminal.ProbeReachabilityAsync` on
  the probe budget, so a Hub that does not answer does not consume the sale timeout.
  `ProbeReachabilityAsync` on a Web Service session still returns null; Wi-Fi and USB
  keep using it before a sale, and it still does not prove the terminal is idle.
  `EcrWebServiceCheckReachabilityRequest` and
  `EcrWebServiceRequestJson.CheckReachability` are for callers who build Hub requests
  themselves. See [Reachability](README.md#reachability).

## 1.0.2 (2026-10-14)

No existing member changed signature or was removed.

### Changed

- **Action required.** An outcome the SDK cannot settle arrives as `EcrResult.Failed`
  (`Failure.Timeout` or `Failure.ConnectionLost`), not `Declined`. Web Service: a timeout,
  network error, empty or unreadable body, HTTP 5xx with nothing readable, or an Amwal Hub
  answer that asks for an inquiry. Wi-Fi / cable: a terminal answer that asks for an
  inquiry. 1.0.1 returned `EcrResult.Declined` with `NextStep.InquireByMerchantReference`
  for these; `Declined.NextStep` is always `None`. Affected: code that branches on
  `Declined.NextStep`, and a `Failed` branch that retries or reports a decline. Action:
  handle these cases in your `Failed` branch, remove the `Declined.NextStep` branches and
  reconcile by merchant reference; never resend. `Failed.Recovered` is null for these (no
  automatic inquiry), so the inquiry is yours. A `Declined` is a refusal: `NextStep` is
  `None`. See
  [Resolve an unknown outcome](README.md#resolve-an-unknown-outcome).
- Web Service: `ResponseTimeout` from `EcrSessions.Plan` is 130 s (1.0.1: 120 s); a value
  of 120 s is raised to 130 s and any other value is kept. Through `Plan`, a call gives
  up after `ConnectTimeout` + `ResponseTimeout`: 140 s with the defaults (1.0.1: 130 s).
  Affected: a timeout or countdown sized to 1.0.1. Action: size it to that deadline; do
  not impose a shorter one.
- `EcrTransactionType` gained `CloseReceipt` (value 5). Affected: an exhaustive `switch`
  over the enum. Action: add a case. `RunAsync` rejects `CloseReceipt` with
  `ArgumentException`, like `Inquiry` and `Receipt`; `EcrTransactionTypes.MenuOptions` is
  unchanged.

### Added

- Close receipt, which asks the terminal to put its receipt away:
  - Wi-Fi / cable: `EcrTerminal.CloseReceiptAsync(merchantReference)`.
  - Web Service: `EcrWebServiceTerminal.CloseReceiptAsync(originalMerchantReference,
merchantReference)`.
  - Either transport: `EcrOpenedSession.CloseReceiptAsync(merchantReference,
originalMerchantReference)`. The argument order differs from `EcrWebServiceTerminal`
    and both are strings, so a swap compiles: pass them by name.
  - The SDK never sends close receipt by itself. Call it from your Close receipt action.
    See [Close receipt](README.md#close-receipt) and
    [Open a session](README.md#ecropenedsession).
- Result type `EcrReceiptClosed` (`Idle`, `Refused`, `Failed`).
- `EcrWebServiceCloseReceiptRequest` and `EcrWebServiceRequestJson.CloseReceipt`, for
  callers who build Hub requests themselves.
- `EcrConfig.WebServiceResponseTimeout` (130 s), applied by `EcrSessions.Plan`.

## 1.0.1 (2026-10-12)

### Changed

- Web Service: `EcrEnvironment.UAT` resolves to a different Hub address than in 1.0.0.
  Update an outbound allow-list entry for the UAT Hub (ask Amwal for the address) and
  retest UAT flows built on 1.0.0. No API changes.

## 1.0.0 (2026-10-08)

### Added

- First release: sale, void, refund and inquiry by receipt number or merchant reference
  over Wi-Fi, cable and Web Service; e-receipt URL over Wi-Fi / cable.
