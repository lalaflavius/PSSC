# Modelul de domeniu

## Orders

`RentalOrder` înregistrează snapshot-ul clientului și al liniilor, perioada închirierii și starea. VO-urile `RentalOrderId`, `CustomerId`, `CustomerName`, `CustomerEmail`, `EventName`, `DeliveryAddress`, `EquipmentId`, `EquipmentCategory`, `RentalPeriod`, `Quantity` și `UnitRentalPrice` validează invarianturile la creare. `RentalOrder.Validate`, `Confirm` și `Cancel` permit numai tranzițiile domeniului; anularea este permisă doar înainte de confirmare (după confirmare există factură și cerere de livrare). `OrderOperations.CheckAvailability` compară cantitățile agregate pe echipament cu stocul fără mentenanță minus toate rezervările care se suprapun inclusiv.

## Billing

`RentalInvoice` păstrează linii calculate pe zile, subtotal, depozit și suma totală de plată (`subtotal + depozit`). `Money` folosește `decimal` și verifică moneda; `Deposit` și `TaxRate` sunt VOs distincte. Starea facturei este `Draft`, `Issued`, `PartiallyPaid` sau `Paid`. Plata trebuie să fie pozitivă și cel mult soldul.

## Fulfillment

`EquipmentDelivery` reține referințe externe Order/Invoice, snapshot-ul liniilor, datele livrării/colectării și rezultatul inspecției. `Inspection` înregistrează condiția, integralitatea și note. Starea reprezintă progresul fizic, nu o proprietate editabilă de API. Confirmarea plății ajunge separat; dispatch cere plata și pregătirea.

## Validare, rezultate și evenimente

Value Objects au constructori privați și smart constructors care întorc `Result`. Erorile sunt hierarchii închise în fiecare assembly. Rezultatele reușite păstrează evenimente tipizate în agregat; eșecurile nu produc evenimente. Evenimentele de integrare din `Contracts` conțin doar snapshots/identificatori și se traduc în orchestration.
