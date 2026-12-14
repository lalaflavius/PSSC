# Workflows principale

## CreateRentalOrder

- **Input:** date client/eveniment/adresă, perioadă inclusivă, ID și cantitate pentru fiecare echipament.
- **Precondiții:** valori valide, perioada începe azi sau ulterior, echipamente active, stoc suficient pe întregul interval.
- **Pași:** Orders construiește VO-uri; citește catalogul și rezervările suprapuse; rulează `CheckAvailability`; creează Draft → Validated → Confirmed; salvează; publică snapshot-ul prin contract de integrare.
- **Coordonare:** Billing creează/emite o singură factură per comandă; Fulfillment creează cererea aferentă facturii.
- **Succes:** comandă, factură și livrare în răspunsul workflow.
- **Erori:** date invalide (400), stoc indisponibil (409), contextul asociat cu eroarea.
- **Persistență/evenimente:** order/linii și invoice/linii și delivery/linii persistate independent.

## IssueRentalInvoice

- **Input:** `RentalOrderConfirmedIntegrationEvent`.
- **Precondiții:** comandă confirmată; linii, client și perioadă valide.
- **Pași:** calculează subtotal pe zile incluse; depozit configurabil; creează Draft → Issued; persistă și întoarce contractul de factură.
- **Erori:** date invalide, duplicate prevenite prin index unic pe orderId.
- **Evenimente:** `RentalInvoiceCreated`, `RentalInvoiceIssued`; contract `RentalInvoiceIssuedIntegrationEvent`.

## RegisterPayment

- **Input:** invoiceId, sumă și referință opțională.
- **Pași:** citește factura; verifică starea/suma/soldul; înregistrează plata; persistă soldul, starea și plata; la Paid publică `InvoicePaidIntegrationEvent`.
- **Erori:** factură inexistentă, stare invalidă, plată non-pozitivă/superioară soldului.

## FulfillRentalOrder

- **Input:** `RentalInvoiceIssuedIntegrationEvent`.
- **Pași:** creează `DeliveryRequested`; comenzile separate pregătesc, expediază, confirmă, planifică colectarea, colectează, inspectează și finalizează.
- **Reguli:** plata integrală este comunicată prin `InvoicePaidIntegrationEvent`; dispatch fără autorizare eșuează. Nu se execută automat operațiuni fizice la crearea cererii.
- **Rezultat:** stare și inspecție persistate; `FulfillmentCompleted` la terminare.
