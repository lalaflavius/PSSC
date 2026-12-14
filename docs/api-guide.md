# Ghid API

Pornește API-ul cu `dotnet run --project src\EventRent.Api\EventRent.Api.csproj` și folosește `/swagger`.

## Catalog

`GET /api/equipment` returnează echipamente active, tarife și cantități.

## Creează comandă și pornește fluxul

`POST /api/orders`

```json
{
  "customerName": "Alex Example",
  "customerEmail": "alex@example.test",
  "eventName": "Conferință de vară",
  "deliveryAddress": "Strada Exemplu 10, Cluj-Napoca",
  "startDate": "2027-07-10",
  "endDate": "2027-07-11",
  "lines": [
    { "equipmentId": "tables", "quantity": 8 },
    { "equipmentId": "chairs", "quantity": 64 },
    { "equipmentId": "sound", "quantity": 1 }
  ]
}
```

Răspunsul oferă order, invoice și delivery IDs. Order-ul este verificat/confirmat; factura este emisă, iar cererea de livrare rămâne în starea `DeliveryRequested`. Intervalele sunt inclusive.

`GET /api/equipment/availability?startDate=2027-07-10&endDate=2027-07-11` verifică stocul disponibil pentru o perioadă anume.

## Plată simulată

`POST /api/invoices/{invoiceId}/payments`

```json
{ "amount": 500.00, "reference": "DEMO-TRANSFER-001" }
```

Suma trebuie să fie pozitivă și să nu depășească soldul. O plată integrală propagă autorizarea către fulfillment.

## Pași de livrare

Folosește `POST /api/deliveries/{deliveryId}/prepare`, apoi `dispatch`, `confirm-delivery`, `schedule-collection`, `collect`, `inspect`, `complete`. Pentru `inspect`:

```json
{ "condition": "Good", "allReturned": true, "notes": "Echipamente returnate fără defecte." }
```

Dispatch înainte de pregătire/plată, inspecția înainte de colectare și completarea înainte de inspecție sunt refuzate. `GET /api/orders`, `/api/invoices` și `/api/deliveries` listează fluxurile; adaugă ID pentru resursa individuală. Răspunsurile erorilor folosesc Problem Details.
