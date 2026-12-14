# Event Storming — EventRent

Evenimentele sunt consemnate în trecut. Actori: Client/Organizator, Administrator vânzări, Operator depozit, Operator livrare și Operator facturare. Exemplele de mai jos descriu comenzi și datele de business; la erori nu se publică evenimente de domeniu.

| Ordine | Eveniment / comandă | Actor / agregat | Date și reguli | Context / următor pas |
|---|---|---|---|---|
| 1 | `RentalOrderCreated` / `CreateRentalOrder` | Client / RentalOrder | client, email, eveniment, adresă, interval inclusiv și linii; trebuie să existe valori valide | Orders → validare |
| 2 | `RentalOrderValidated` / `ValidateRentalOrder` | Sistem / RentalOrder | comandă completă și linii cu cantități pozitive | Orders → verificare stoc |
| 3 | `EquipmentAvailabilityChecked` / `CheckEquipmentAvailability` | Administrator / Equipment inventory | interval și cantități; scade doar rezervările confirmate cu date suprapuse | Orders → confirmare sau eroare tipizată |
| 4 | `RentalOrderConfirmed` / `ConfirmRentalOrder` | Sistem / RentalOrder | numai ordine validate, stoc suficient | Orders → integrare Billing |
| 5 | `EquipmentReserved` / `ReserveEquipment` | Sistem / inventar | cantitățile order-line sunt alocate intervalului | Orders; disponibilitatea ulterioară se calculează din orders confirmate |
| 6 | `RentalOrderCancelled` / `CancelRentalOrder` | Client / administrator / RentalOrder | starea anulată eliberează disponibilitatea | Orders; rezervarea nu mai intră în calcul |
| 7 | `RentalInvoiceCreated` / `IssueRentalInvoice` | Operator facturare / RentalInvoice | snapshot comandă confirmată, tarif × zile, depozit configurat | Billing → emitere |
| 8 | `RentalInvoiceIssued` / `IssueRentalInvoice` | Billing / RentalInvoice | total și sold inițial, stare Issued | Billing → contract către Fulfillment |
| 9 | `PaymentRegistered` / `RegisterPayment` | Client / Billing | referință simulată, sumă pozitivă, cel mult sold | Billing → recalcul sold |
| 10 | `RentalInvoicePartiallyPaid` / `RegisterPayment` | Billing / RentalInvoice | sold rămas pozitiv | Billing; se pot adăuga plăți |
| 11 | `RentalInvoicePaid` / `RegisterPayment` | Billing / RentalInvoice | sold exact zero | Billing → `InvoicePaidIntegrationEvent` |
| 12 | `DeliveryRequested` / `RequestDelivery` | Sistem / EquipmentDelivery | invoice/order, adresă, date și linii | Fulfillment → depozit |
| 13 | `EquipmentPrepared` / `PrepareEquipment` | Operator depozit / EquipmentDelivery | numai DeliveryRequested | Fulfillment → dispatch |
| 14 | `EquipmentDispatched` / `DispatchEquipment` | Operator livrare / EquipmentDelivery | pregătit și invoice fully paid | Fulfillment → confirmare |
| 15 | `EquipmentDelivered` / `ConfirmDelivery` | Operator livrare / EquipmentDelivery | numai Dispatched | Fulfillment → planificare retur |
| 16 | `CollectionScheduled` / `ScheduleCollection` | Operator livrare / EquipmentDelivery | numai Delivered | Fulfillment → colectare |
| 17 | `EquipmentCollected` / `CollectEquipment` | Operator livrare / EquipmentDelivery | numai CollectionScheduled | Fulfillment → inspecție |
| 18 | `EquipmentInspected` / `InspectReturnedEquipment` | Operator depozit / EquipmentDelivery | condiție, integralitate și note | Fulfillment → completare |
| 19 | `FulfillmentCompleted` / `CompleteFulfillment` | Sistem / EquipmentDelivery | numai Inspected | Fulfillment; închidere proces |

## Integrare între contexte

- `RentalOrderConfirmedIntegrationEvent`: Orders → orchestration → Billing, cu date client/eveniment/adresă/perioadă/linii.
- `RentalInvoiceIssuedIntegrationEvent`: Billing → orchestration → Fulfillment, cu referințe invoice/order, client, adresă, date și linii.
- `InvoicePaidIntegrationEvent`: Billing → orchestration → Fulfillment; plata integrală autorizează dispatch.

Aceste contracte nu sunt entități sau agregate. Apelurile sunt sincrone în monolit, iar bazele de date rămân izolate.
