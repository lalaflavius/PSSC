# Bounded contexts

## Orders

- **Responsabilitate:** catalog, disponibilitate, comenzi și rezervări temporale.
- **Agregat:** `RentalOrder`, cu stări `Draft`, `Validated`, `Confirmed`, `Cancelled`.
- **Value Objects:** `RentalPeriod`, `Quantity`, `EquipmentId`; liniile păstrează snapshot de nume și tarif.
- **Operații/evenimente:** validare, verificare disponibilitate, confirmare, anulare; `RentalOrderConfirmed`/`RentalOrderCancelled`.
- **Persistență:** `OrdersDbContext`; catalog `EquipmentRow`, ordine/linii `OrderRow`/`OrderLineRow`.
- **Regulă cheie:** disponibilitatea ține cont de total minus mentenanță și de toate comenzile confirmate suprapuse. Zilele de început și sfârșit sunt incluse.

## Billing

- **Responsabilitate:** snapshot de factură, subtotal, depozit, sold, plăți simulate.
- **Agregat:** `RentalInvoice`, stări `Draft`, `Issued`, `PartiallyPaid`, `Paid`.
- **Value Objects/entități:** `Money` (decimal, monedă), `InvoiceLine`; depozitul este configurat la 30% implicit.
- **Operații/evenimente:** creare și emitere factură, înregistrare plată; `RentalInvoiceIssued`, `PaymentRegistered`; plata integrală produce contractul `InvoicePaidIntegrationEvent`.
- **Persistență:** `BillingDbContext`, cu rânduri pentru facturi, linii și plăți.
- **Reguli cheie:** plata este pozitivă, nu depășește soldul; factura plătită nu acceptă plăți suplimentare.

## Fulfillment

- **Responsabilitate:** pregătirea și livrarea echipamentului, colectare și inspectarea returului.
- **Agregat:** `EquipmentDelivery`; stări `DeliveryRequested → EquipmentPrepared → Dispatched → Delivered → CollectionScheduled → Collected → Inspected → Completed`.
- **Value Objects:** `Quantity`, `Inspection` (condiție, returnare completă, note).
- **Operații/evenimente:** fiecare etapă este comandă separată; evenimentele corespund tranzițiilor.
- **Persistență:** `FulfillmentDbContext`, cu livrări și linii.
- **Regulă cheie:** dispatch doar după pregătire și confirmarea plății; inspecția doar după colectare; completarea doar după inspecție.

## Contracte și dependențe

`RentalOrderConfirmedIntegrationEvent` transmite snapshot-ul Orders → Billing. `RentalInvoiceIssuedIntegrationEvent` inițiază Fulfillment; `InvoicePaidIntegrationEvent` deblochează dispatch. Contractele sunt DTO-uri publice independente de modelele interne. `Orchestration` cunoaște serviciile contextelor și coordonează evenimentele; niciun context nu interoghează baza altuia.
