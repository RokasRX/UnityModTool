# Architektūros dokumentas

**Projektas:** UnityModTool. Sistema skirta vienoje darbalaukio programoje peržiūrėti, redaguoti, importuoti ir eksportuoti Unity žaidimų išteklius.

## Projektavimas galutinėje sistemoje

**Naudotojo veiksmas:** Naudotojas atveria Unity asset failą, hierarchijos sąraše pasirenka `Mesh` arba `Texture2D` komponentą ir tą išteklių peržiūri. 3D modelio atveju naudotojas taip pat gali nuvilkti palaikomą modelio failą į peržiūros lauką, o programa pakeičia pasirinktą Unity mesh duomenis atmintyje. Po to naudotojas išsaugo visą asset failą **Save** arba **Save As...** veiksmu. Įvestis – asset failo kelias ir pasirinktą išteklių/naują failą nusakantis kelias; rezultatas – atnaujintas komponentas ir sėkmingai parašytas asset failas arba aiški klaidos žinutė.

### Sistemos schema

```mermaid
flowchart LR
    U["Naudotojas"] --> UI["Avalonia sąsaja ir View"]
    UI --> VM["MVVM ViewModel moduliai"]
    VM --> CORE["Išteklių konvertavimo ir paruošimo taisyklės"]
    CORE --> LIB[("AssetsTools.NET ir Assimp bibliotekos")]
    LIB --> FILE[("Vietinis Unity asset/modelio failas")]

    VM -->|Pasirinktas komponentas ir asset failas| CORE
    CORE -->|Pakeisti AssetTypeValueField duomenys| VM
```

| Komponentas schemoje | Atsakomybė šiame scenarijuje | Vieta galutiniame kode |
| --- | --- | --- |
| Naudotojas | Pasirenka asset failą ir `Mesh` komponentą, nuvilka importuojamą modelį, patvirtina arba atšaukia klaidą. | [README „Using the program“](README.md) |
| Avalonia sąsaja ir View | Priima failų vilkimą ir mygtukų/meniu veiksmus, perduoda kelio ir formato informaciją ViewModel. | [VisualPreviewView.axaml.cs](UnityModTool/Views/VisualPreviewView.axaml.cs), [OpenFilesView.axaml.cs](UnityModTool/Views/OpenFilesView.axaml.cs) |
| MVVM ViewModel moduliai | Bendrauja su pasirinktu failu ir komponentu, tikrina, ar veiksmui yra tinkamas aktyvus objektas, ir valdo būsenos bei klaidų pranešimus. | [OpenFilesViewModel.cs](UnityModTool/ViewModels/OpenFilesViewModel.cs#L41), [SceneHierarchyViewModel.cs](UnityModTool/ViewModels/SceneHierarchyViewModel.cs#L74), [ComponentViewModel.cs](UnityModTool/ViewModels/ComponentViewModel.cs#L41) |
| Išteklių konvertavimo ir paruošimo taisyklės | Dekoduoja esamą Unity duomenį, importuojamą modelį paverčia Unity VertexData/IndexBuffer struktūra ir tikrina ribas bei palaikomą duomenų formą. | [UnityMeshAssetConverter.cs](UnityModTool/AssetHandling/UnityMeshAssetConverter.cs#L20), [UnityMeshAssetDecoder.cs](UnityModTool/AssetHandling/UnityMeshAssetDecoder.cs), [AssetTypeFieldJsonConverter.cs](UnityModTool/AssetHandling/AssetTypeFieldJsonConverter.cs#L20) |
| AssetsTools.NET ir Assimp bibliotekos | Skaito/rašys Unity asset struktūrą ir konvertuoja įvairius modelių failus. | [AssimpMeshFormatCodec.cs](UnityModTool/AssetHandling/AssimpMeshFormatCodec.cs), [AssetWorkspace.cs](UnityModTool/AssetHandling/AssetWorkspace.cs#L10) |
| Vietinis Unity asset/modelio failas | Yra patikimumo ribą turinti įvestis/išvestis; pakeitimai rašomi tik po naudotojo Save veiksmo. | [AssetsFileViewModel.cs](UnityModTool/ViewModels/AssetsFileViewModel.cs#L57) |

**Pasirinkimas ir jo pagrindimas:** Modelio importui sukurta `IMeshFormatCodec` sąsaja ir `AssimpMeshFormatCodec` įgyvendinimas. Taip ViewModel nepriklauso nuo konkretaus Assimp API; formatų bibliotekos keitimas ar testinis pakaitalas liečia tik įgyvendinimą. Sprendimas matomas [IMeshFormatCodec.cs](UnityModTool/AssetHandling/IMeshFormatCodec.cs), [AssimpMeshFormatCodec.cs](UnityModTool/AssetHandling/AssimpMeshFormatCodec.cs) ir jo naudojime [VisualPreviewViewModel.cs](UnityModTool/ViewModels/VisualPreviewViewModel.cs#L233). Tai sumažina MVVM ir formatų konvertavimo priklausomybę bei palengvina testavimą. Be to, `ComponentViewModel` atskiria rodomą/pakeičiamą reikšmę nuo `AssetsTools.NET` detalės ir vieningai žymi modifikuotą komponentą bei persiunčia duomenų pakeitimo įvykius sąsajos peržiūroms.

**Nedidelis pakeitimas ir testas:** Mesh importo klaidos elgesį galima pakeisti taip, kad netinkamam submesh dydžiui programa neatliktų konversijos ir nepakeistų originalių duomenų. Kodo vieta – [UnityMeshAssetConverter.ValidateGeometry](UnityModTool/AssetHandling/UnityMeshAssetConverter.cs#L74). Testo įvestis – importuojamas `MeshGeometry`, kurio submesh pradinis indeksas nėra ankstesnio submesh pabaigoje; laukiamas `InvalidOperationException` ir nepakeistas originalus komponentas. Šį požiūrį jau atitinkantys validavimo testai pateikti [UnityMeshAssetConverterTests.cs](UnityModTool.Tests/UnityMeshAssetConverterTests.cs).

Per gynimą bus paleisti II etapo testai: `dotnet test ./UnityModTool.Tests/UnityModTool.Tests.csproj`. Pakartotinai paleidus testų rinkinį šiame projekto variante, visi 52 testai praėjo, klaidų nebuvo.

## Pagrindinis kokybės atributas

**Atributas ir įgyvendintas sprendimas:** **Patikimumas**. Naudotojas manipuliuoja dvejetainiais žaidimo failais, todėl netinkamas importas ar išsaugojimas neturi tyliai sugadinti failo ar prarasti pakeitimus. Kodas riboja palaikomas Unity mesh struktūras, tikrina indeksus, submesh ribas, baigtines skaičių reikšmes ir VertexChannel atitikimą. Klaidos konvertuojamos į žinutes, o įrašymas naudoja laikiną failą ir perkelia jį tik po sėkmingo asset failo parašymo. Be automatinių testų, atliktas ir rezultatų palyginimas: 10 modelių, importuotų Unity ir UnityModTool keliu, raw bytes SHA-256 kontrolinės sumos sutapo. Tai patvirtina, kad šiame bandyme abiem būdais gauti modelių duomenys baitas į baitą vienodi; tai nėra garantija visiems žaidimams ar nepalaikomiems modelių tipams. Vietos: [UnityMeshAssetConverter.cs](UnityModTool/AssetHandling/UnityMeshAssetConverter.cs#L74), [VisualPreviewViewModel.cs](UnityModTool/ViewModels/VisualPreviewViewModel.cs#L233), [AssetsFileViewModel.cs](UnityModTool/ViewModels/AssetsFileViewModel.cs#L57).

**Pakartojamas bandymas:** Aplinka – Linux, `.NET 10 SDK`. Pradiniai duomenys – projektiniai testai su netinkamais failais, keliais modelio konversijos atvejais ir laikinomis išvesties vietomis. Vykdykite iš repozitorijos šaknies:

```sh
dotnet test ./UnityModTool.Tests/UnityModTool.Tests.csproj
```

Svarbiausi bandymai: [ApplicationWorkflowTests.cs](UnityModTool.Tests/ApplicationWorkflowTests.cs) tikrina netinkamų asset failų atmetimą ir saugų Save As elgesį; [UnityMeshAssetConverterTests.cs](UnityModTool.Tests/UnityMeshAssetConverterTests.cs) tikrina mesh konversijos ir ribines klaidas; [AssetTypeFieldJsonConverterTests.cs](UnityModTool.Tests/AssetTypeFieldJsonConverterTests.cs) tikrina JSON atšifravimo klaidas.

| Sėkmės kriterijus | Faktinis rezultatas | Išvada ir įrodymas |
| --- | --- | --- |
| Automatiniai testai turi veikti be klaidų ir neturi sugadinti esamų scenarijų. | `dotnet test` pateikė: 52/52 testai pavyko, 0 nepavyko. | Kriterijus pasiektas šiame testų rinkinio variante. Rezultatas patvirtintas vykdant testų komandą, o testų pradinės sąlygos ir laukiamas elgesys pateikti `UnityModTool.Tests` projekte. |
| 10 modelių, eksportuotų iš Unity ir UnityModTool paruošto asset failo, atitinkamų raw bytes SHA-256 kontrolinės sumos turi sutapti. | Visų 10 modelių SHA-256 kontrolinės sumos sutapo. | Kriterijus pasiektas šiam bandymo rinkiniui: abiejų kelių rezultatai baitas į baitą vienodi. Pakartojant bandymą reikia palyginti atitinkamų 10 modelių raw bytes iš abiejų išsaugotų failų. |

## SaaS veikimas ir paleidimas

**Prisijungimas ir klientų izoliacija:** Ši programa nėra SaaS, serverio ar kelių organizacijų sistema. Autentifikavimo ir organizacijos izoliacijos mechanizmo nėra; ji turi tik vietinį Windows/Linux/macOS darbalaukio procesą ir vartotojo vietinius failus.

**Rolės:** Serverio ar vartotojo rolei šioje sistemoje nėra. Rolėmis pagrįstas veikimas neįgyvendintas, nes trūksta serverio ir kelių naudotojų aplinkos.

**Kliento konfigūracija:** Organizacijų nustatymai arba kelių kliento aplinkų izoliacija nėra taikoma. Veikiantys nustatymai yra tik `Avalonia` sąsaja ir vietiniai failų keliai; vienas klientas/A organizacija neturi atskiro serverio konfigūracijos nustatymo.

**API užklausa:** HTTP API nėra. Užklausą Vidaus sluoksniams atitinka `VisualPreviewViewModel.ImportModelFileAsync(...)` iškvietimas: View priima kelį, ViewModel Asynchronous metodo `Task.Run` konvertuoja failą per `AssimpMeshFormatCodec.Import(...)`, po to `UnityMeshAssetConverter.Convert(...)` paruošia naujus asset duomenis ir `ComponentViewModel.ReplaceData(...)` atnaujina atminties reikšmę. Procesas yra be sesijos būsenos ir galėtų būti atkurtas bet kuriame darbalaukio procese iš to paties failinio įvesties kelio.

**Vietinis paleidimas:** Po `.NET 10 SDK` įdiegimo šakniniame terminale reikalinga komanda:

```sh
dotnet run --project ./UnityModTool/UnityModTool.csproj
```

Paruošimas aprašytas [README.md](README.md#build-and-run-from-source). Vietinių konteinerių paleidimo konfigūracijos šioje versijoje nėra: programa naudojamą Unity failų prieigą, `classdata.tpk` ir Assimp/Avalonia bibliotekas įkerta kaip darbalaukio procesas. Todėl Docker konfigūracijos ir aplinkos kintamųjų reikalingumo šiame projekte nėra.

## Architektūros dokumentas ir AI

### Kas pasikeitė nuo I etapo ir kodėl

**Pradinis projektas:** [I etapo projektavimo dokumentas](1-etapas.md).

| I etapo planas | Galutinis sprendimas | Pakeitimo priežastis ir pasekmė |
| --- | --- | --- |
| 3D, tekstūrų, garsų ir teksto eksportas/importas. | Įgyvendintas 3D modelių, tekstūrų ir komponento byte/JSON importas/exportas; garsų atskiras eksportas neįgyvendintas. | Ribotas praktiškai įgyvendinimo laikas ir esami duomenų dekoderiai. Rezultatas atitinka svarbiausią demonstracinę galimybę, bet ne visa pradinė apimtis. |
| Darbo greičio kokybės atributas: tą pačią modifikaciją sukurti bent perpus greičiau nei įprastais įrankiais. | Patikimumas pasirinktas pagrindiniu atributu; darbo greitis aprašytas kaip antras atributas, kurio tikslas – bent 2 kartus sutrumpinti mesh pakeitimo laiką. | Programa leidžia importuoti modelį tiesiai į pasirinktą Unity `Mesh`, todėl nebereikia Unity projekte importuoti modelio, derinti jo nustatymų, kurti projekto ir perkelti raw bytes. Užfiksuotas 10 modelių bandymas parodė apie 2,33 karto greitesnį darbą net palyginus su palankiausiu Unity variantu. |
| AI nebus sistemos funkcija. | AI sistemos funkcija neįgyvendinta. | Palaikytas pradinis spraneimas: AI naudojamas tik kūrimo ir dokumentavimo proceso pagalbai. |

### AI panaudojimas

AI buvo panaudotas kurti ir struktūrizuoti dokumentaciją bei analizuoti esamą projektą. Praktinis kodas iš generuotų pasiūlymų nebuvo tiesiogiai priimtas be peržiūros.

| Įrankis ir užduotis | Kas sugeneruota ir panaudota | Ką atmetėte ar perrašėte ir kodėl | Kaip patikrinote |
| --- | --- | --- | --- |
| Copilot SDK in VS Code – šio dokumento turinio struktūrizavimas | Sukurta schema, funkcijų ir aiškinimų juodraštis pagal I etapą ir programos kodą. | Perrašytos ar pašalintos bendros ar nerealizuotos galimybės; atsakomybės ir faktai susieti tik su projekto failais. | Patikrinta peržiūrėjus nuorodas, vykdant testus ir lyginant su `README.md`. |

**AI kaip sistemos funkcija:** Nenaudojama.

## Papildomų balų įrodymai

**Mobilioji aplikacija** – Neįgyvendinta.

**Diegimas debesyje** – Neįgyvendinta.

**AI pagrįsta pagrindinė funkcija** – Neįgyvendinta.

**Antras kokybės atributas – darbo greitis:** Įgyvendinta tiesioginio modelio importo į pasirinktą Unity `Mesh` funkcija ([VisualPreviewViewModel.cs](UnityModTool/ViewModels/VisualPreviewViewModel.cs#L233), [UnityMeshAssetConverter.cs](UnityModTool/AssetHandling/UnityMeshAssetConverter.cs#L20)). Ji leidžia praleisti įprastame procese reikalingus veiksmus: modelio paruošimą Unity projekte, importo nustatymų derinimą, projekto kūrimą ir raw bytes perkėlimą į žaidimo failą. Skirtingo dydžio modelių rinkinių bandymuose UnityModTool darbo eiga išliko greitesnė už Unity kelią, nors tikslus laiko skirtumas priklauso nuo modelių kiekio ir kitų sąlygų. Kiekybiniam palyginimui aprašytame 10 modelių bandyme UnityModTool užtruko apie 1 min. 45 sek. (105 sek.).

**Pakartojamas bandymas:** Pasirinkti vieną ar daugiau paruoštų 3D modelių failų ir atitinkamus tikslinius Unity `Mesh` komponentus; galutinis rezultatas – išsaugotas Unity žaidimo asset failas su pakeistais modeliais. Tą patį modelių rinkinį apdoroti (A) Unity keliu: sukurti arba atidaryti Unity projektą, importuoti modelius ir suderinti nustatymus, atlikti build, perkelti raw bytes į žaidimo failą; ir (B) UnityModTool keliu: atverti žaidimo asset failą, pasirinkti atitinkamus `Mesh` komponentus, importuoti modelius ir išsaugoti failą. Laiką matuoti nuo pirmo veiksmo iki galutinio išsaugoto failo. Bandymą pakartoti su skirtingo dydžio modelių rinkiniais, nes laikas kinta priklausomai nuo modelių kiekio. Viename kiekybiškai užfiksuotame bandyme naudoti 10 modelių; Unity trukmės sudedamosios dalys, įskaitant atidarymo/sukūrimo ir pirmo/paskesnio build skirtumus, pateiktos lentelėje. Patikimumą patikrinti apskaičiuojant kiekvieno modelio raw bytes SHA-256 abiejuose galutiniuose failuose ir palyginant sumas.

| Sėkmės kriterijus | Faktinis rezultatas | Išvada ir įrodymas |
| --- | --- | --- |
| Modelių importavimo ir asset failo išsaugojimo darbo eiga UnityModTool turi būti greitesnė už Unity kelią; greitį palyginti su vienodais įvesties duomenimis ir galutiniu rezultatu, atsižvelgiant į skirtingus rinkinių dydžius. | Kiekybiškai užfiksuotame 10 modelių bandyme Unity geriausiu atveju: esamo projekto atidarymas ~5 s + mesh importas ir nustatymai ~55 s + paskesnis build ~5 s + raw bytes perkėlimas ~180 s = ~245 s (4 min. 5 s). UnityModTool: ~105 s (1 min. 45 s). Santykis 245/105 ≈ 2,33. Bandymuose su skirtingu modelių kiekiu UnityModTool taip pat išliko greitesnė, nors tikslus santykis kinta. | Rezultatai rodo, kad greitesnė yra pati darbo eiga, o ne vien konkretaus 10 modelių rinkinio atvejis. 10 modelių bandyme UnityModTool užtruko apie 43 % Unity laiko (apie 57 % trumpesnė trukmė); šis skaičius yra konkretaus kiekybinio bandymo rezultatas, o ne universalus santykis visiems rinkinių dydžiams. |
| Įprasto projekto pradinis paruošimas ir pirmasis build taip pat įtraukiami, jei jie reikalingi. | Naujo Unity projekto sukūrimas ~50 s vietoje esamo atidarymo ~5 s; pirmasis build ~25 s vietoje paskesnio ~5 s. Su nauju projektu ir pirmu build Unity kelias sudaro ~310 s (5 min. 10 s). | Šis variantas dar labiau padidina skirtumą; pagrindinė išvada sąmoningai remiasi konservatyvesniu ~245 s esamo projekto ir paskesnio build palyginimu. |
| Kiekvieno iš 10 modelių raw bytes SHA-256 kontrolinės sumos Unity ir UnityModTool galutiniuose failuose turi sutapti. | Patikrinti 10 modelių; visų modelių SHA-256 kontrolinės sumos idealiai sutapo. | Kriterijus pasiektas šiam bandymui: importuoto modelio raw bytes duomenys tarp abiejų variantų sutapo baitas į baitą. |
