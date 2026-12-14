# EventRent

EventRent este o aplicație modulară pentru închirierea echipamentelor necesare evenimentelor. Proiectul demonstrează Domain-Driven Design și compunerea funcțională cu `Result`, `Map`, `Bind` și `MapError`.

## Funcționalități

- Catalog de echipamente demonstrativ și verificarea disponibilității pe intervale calendaristice inclusive.
- Crearea/confirmarea comenzilor; stocul rezervat se calculează numai pentru comenzile confirmate și intervale suprapuse.
- Emiterea facturilor, depozit configurabil (implicit 30%) și plăți simulate cu sold restant.
- Cerere de livrare, pregătire, expediere numai după plata integrală, confirmarea livrării, colectare și inspecția returului.
- API REST cu Swagger și trei baze SQLite izolate.

## Arhitectură și tehnologie

Soluția `EventRent.sln` țintește .NET 10 și conține `BuildingBlocks`, `Contracts`, `Orders`, `Billing`, `Fulfillment`, `Orchestration`, `Api` și teste xUnit. Fiecare bounded context deține propriul model EF Core și fișier SQLite; orchestration transmite contracte de integrare, fără acces direct la tabelele altui context. Agregatele au stări ca sum types închise, iar validările domeniului întorc erori tipizate.

Vezi [arhitectura](docs/architecture.md), [bounded contexts](docs/bounded-contexts.md), [modelul de domeniu](docs/domain-model.md), [workflows](docs/workflows.md) și [Event Storming](docs/event-storming.md).

## Cerințe și rulare

- .NET SDK 10.0+
- Nu sunt necesare servicii externe sau chei API.

```powershell
dotnet restore EventRent.sln
dotnet build EventRent.sln
dotnet test EventRent.sln
dotnet run --project src\EventRent.Api\EventRent.Api.csproj
```

Testul HTTP end-to-end (pornește și oprește API-ul, verifică Swagger și execută fluxul complet; elimină baza de date demonstrativă creată de test):

```powershell
& 'C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe' -NoProfile -File scripts\smoke-test.ps1
```

La pornirea API-ului, `EnsureCreated` creează `data\eventrent-orders.db`, `data\eventrent-billing.db` și `data\eventrent-fulfillment.db`; catalogul Orders este populat cu 10 produse. Proiectul folosește inițializare demonstrativă `EnsureCreated`; migrările EF Core versionate nu sunt incluse încă.

Deschideți adresa afișată de Kestrel urmată de `/swagger` (implicit `https://localhost:5001/swagger` sau `http://localhost:5000/swagger`). Exemplele de request-uri sunt în [ghidul API](docs/api-guide.md).

## Scenariu de demonstrație

1. `GET /api/equipment` pentru catalog și `GET /api/equipment/availability?startDate=2027-07-10&endDate=2027-07-11` pentru stoc pe perioadă.
2. `POST /api/orders` cu intervalul și liniile; endpoint-ul verifică stocul și coordonează comanda confirmată, factura și cererea de livrare.
3. `POST /api/invoices/{invoiceId}/payments` cu plata integrală (subtotal + depozit) sau cu plăți parțiale succesive.
4. `POST /api/deliveries/{deliveryId}/prepare`, apoi `dispatch`, `confirm-delivery`, `schedule-collection`, `collect`, `inspect`, `complete`.
5. `GET /api/orders`, `/api/invoices`, `/api/deliveries` pentru urmărirea stărilor.

Intervalele sunt inclusiv-calendaristice; tariful se multiplică cu numărul de zile inclusiv. Depozitul este separat de subtotal și este 30% implicit, configurabil prin `Billing__DepositPercentage` (fracție între `0` și `1`). Taxele/VAT nu sunt calculate. Plățile sunt simulări, nu tranzacții bancare.
