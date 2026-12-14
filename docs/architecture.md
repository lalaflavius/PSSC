# Arhitectură

EventRent este un modular monolith ASP.NET Core/.NET 10, nu un set de microservicii. Structura compilează în assembly-uri distincte: `BuildingBlocks` oferă `Result<T,E>` și evenimente, `Contracts` definește mesajele inter-context, iar `Orders`, `Billing` și `Fulfillment` dețin fiecare propriul domeniu, aplicație și infrastructură EF Core. `Orchestration` coordonează procesele, iar `Api` expune DTO-uri prin Minimal APIs.

## Izolare și dependențe

`Orders → Billing → Fulfillment` este comunicarea conceptuală prin evenimente-contract, coordonată de `RentalWorkflow`. Billing primește snapshot-ul unei comenzi confirmate; Fulfillment primește datele facturii emise; plata integrală produce `InvoicePaidIntegrationEvent`, care autorizează expedierea. Contractele nu referă agregate sau entități EF. Fiecare context are propriul `DbContext`, interfață repository în Application, implementare EF Core în Infrastructure și fișier SQLite în `data/`. API-ul creează schemele locale la start cu `EnsureCreated`.

## Persistență, bani și concurență

EF Core SQLite persistă echipamente, comenzi/linii, facturi/linii/plăți și livrări/linii. Rezervările sunt deduse din linii ale comenzilor cu stare `Confirmed`, filtrate după suprapunerea inclusivă `startA <= endB && startB <= endA`. Verificarea și scrierea sunt serializate cu o poartă asincronă în proces; pentru mai multe instanțe ale aplicației, locking-ul trebuie înlocuit cu tranzacție/coordonare distribuită.

## Funcțional

Validarea de domeniu folosește `Result` și uniuni de erori, în loc de excepții ca flux normal. Value Objects au constructori privați. Stările sunt sum types imutabile. EF folosește rânduri de persistență independente și transformări explicite în/afară din modelul de domeniu.

## Decizii și limite

Workflow-ul Orders verifică disponibilitatea, apoi creează/validează/confirmă și persistă comanda. Orchestration emite apoi factura și cererea de fulfillment în apeluri sincrone; acestea nu sunt o tranzacție distribuită și nu există outbox/retry. În caz de eroare ulterioară se poate relua emiterea (invoice unique după order; delivery unique după invoice). Mecanismul inițial de creare a schemelor este `EnsureCreated`, nu migrații. Nu există taxe, furnizor de plăți real sau frontend.
