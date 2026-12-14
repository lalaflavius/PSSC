# Convenții pentru EventRent

- Țintește exclusiv .NET 10; păstrează separarea modulară și proiectele bounded-context.
- Orders, Billing și Fulfillment își dețin fiecare domeniul, aplicația, infrastructura și baza proprie. Nu accesa entități, repo-uri sau DbContext ale altui context.
- Folosește `EventRent.Contracts` pentru integrare și orchestration pentru coordonarea workflow-urilor.
- Modelează Value Objects ca record-uri imutabile cu constructor privat și `Create` smart constructor care întoarce `Result<TValue,TError>`. Nu ocoli validarea prin constructori/setteri publici.
- Reprezintă stările agregatelor prin sum types închise și tranziții explicite; nu folosi status enum/string editabil în domeniu.
- Păstrează operațiile de domeniu pure, injectează dependențele numai în aplicație și compune operațiile eșuabile prin `Bind`; folosește `Map` la transformări pure și `MapError` la limitele workflow-urilor.
- Erorile sunt tipizate. Emite evenimente de domeniu numai la succes; un eșec este un `Result` eșuat, niciodată eveniment.
- Păstrează EF Core și configurarea bazei în infrastructură. Fiecare bounded context are fișier SQLite separat.
- Endpoint-urile și DTO-urile doar validează protocolul, mapează și traduc erorile HTTP; nu conțin reguli de business. Nu introduce logică de domeniu în endpoint-uri sau în configurația EF.
- Folosește `decimal` pentru bani. Adaugă teste xUnit focalizate pentru tranziții, reguli, suprapunerea intervalelor, persistență și integrare.
- Codul este denumit în engleză; documentația orientată către utilizatori este în română.
