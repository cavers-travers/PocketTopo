# PocketTopo 2.000 (wersja rozwojowa)

**English summary.** PocketTopo is a cave surveying program by Beat Heeb (version 1.372 for Pocket PC
and Windows). This project revives it as version 2.000: a Windows build on .NET Framework 4.8
(Windows 7 and newer), an Android port sharing the same core, full compatibility with `.top` files,
direct Bluetooth LE support for the Cavway X1 (and experimental DistoX-BLE, BRIC4/5, SAP5/6),
loop closure, sketches pinned to the survey, markers with photos, new exports (Survex, Walls, KML, SVG)
and 11 languages. The source was recovered from PocketTopo 1.372 with the ILSpy decompiler and is
published with the agreement of the original author, Beat Heeb. Licence: GNU GPL version 3 (see `LICENSE`).
Ready-to-use programs (Windows zip and Android APK) are on the Releases page.
The list of changes in English is in `Changes_EN.txt`.

Kod źródłowy odtworzony dekompilatorem ILSpy 11.3 z PocketTopo 1.372 (autor oryginału: Beat Heeb),
opublikowany za zgodą autora. Licencja: GNU GPL w wersji 3 (plik `LICENSE`).
Gotowe programy są na stronie Releases.

## Kompilacja

Potrzebny jest .NET SDK 8 (lub nowszy). W tym folderze:

    dotnet build -c Release

Gotowy program jest w `bin\Release\net48\`. Do innego komputera trzeba skopiować **cały** ten folder
(PocketTopo.exe, pliki *.dll i podfoldery de, fr, pl, sl z tłumaczeniami).

## Wymagania na komputerze docelowym

- Windows 7 SP1 lub nowszy (32- lub 64-bit)
- .NET Framework 4.8 (w Windows 10/11 jest wbudowany; na Windows 7 trzeba go doinstalować)

## Kod Pocket PC

Fragmenty działające tylko na Pocket PC (.NET Compact Framework) są otoczone blokami `#if POCKETPC`.
W kompilacji na PC są pomijane, ale zostają w źródłach.

## Zmiany względem PocketTopo 1.372

- Tabela ma kolumnę „Dekl.” z deklinacją magnetyczną. Pierwszy wiersz każdej tury jest wyróżniony.
  Wartość można zmienić w tabeli; zmiana dotyczy całej tury i można ją cofnąć.
- Prawy przycisk na wierszu → „Deklinacja od tego wiersza…” zmienia deklinację (a także datę i komentarz)
  tylko od tego wiersza w dół, do końca tury. Powtórzone pomiary tego samego ciągu zostają razem.
- Kolumna „Data” (RRRR.MM.DD) z datą tury, edytowana tak samo jak deklinacja. Format pliku `.top` bez zmian.
- Opcja „Nowa tura przy zmianie dnia” (domyślnie włączona): pomiar z przyrządu odebrany innego dnia niż data
  bieżącej tury trafia do nowej tury z dzisiejszą datą. Nie dotyczy wierszy wpisywanych ręcznie.
- Deklinację tury oznaczonej jako „auto” można zmienić (w oryginale pole było zablokowane).
- Deklinacja przyjmuje przecinek i kropkę. W oryginale wpis z niewłaściwym separatorem zerował ją bez ostrzeżenia.
- Po poprawieniu bieżącej tury nowe pomiary dostają poprawioną deklinację.
- Na PC pole edycji komórki pojawia się w komórce, a nie poza oknem.

## Cavway X1

- Wybór: Opcje → Port → „Cavway X1 (BLE)”. Bluetooth Low Energy działa na Windows 10 i 11; stan połączenia widać w tytule okna.
- Parowanie w Windows nie jest potrzebne (w przyrządzie: BLE options → Force pair = OFF).
- Przyrząd wysyła wartości już po kalibracji. Kalibrację robi się w samym przyrządzie, program jej nie obsługuje.
- Odbiór jest potwierdzany dopiero po wpisaniu pomiaru do tabeli. Niepotwierdzony pomiar przyrząd wysyła ponownie.
- Data tury pochodzi z zegara przyrządu (gdy opcja „Nowa tura przy zmianie dnia” jest włączona).
- Znaczniki (Generic, Backsight, Ridge, Feature) i ostrzeżenie ACC ERR trafiają do komentarza pomiaru.
- Protokół: dokument producenta „Cavway X1 Communication Protocol” 1.0 (github.com/tswcmpass/Cavwaydocs).
- Sprawdzone z prawdziwym przyrządem na Windows 11 (15.12.2026).

## DistoX-BLE, BRIC4/5, SAP5/6 (eksperymentalnie, `Cavway.cs`, `CavwayRadio.cs`)

- Wybór: PC – Opcje → Port, Android – Przyrząd → Wybierz przyrząd. Przyrząd szukany po nazwie (DistoX…/XBLE…, BRIC…, SAP…/Shetland…), bez parowania.
- DistoX-BLE: usługa Nordic UART, pakiet 17 bajtów = dwa pakiety DistoX; potwierdzenie `data:` + `0x55|bit` jak w Cavway.
- SAP5: 8 bajtów jak DistoX, bez potwierdzeń. SAP6: 17 bajtów (numer, azymut, nachylenie, przechył [°], odległość [m] jako float), potwierdzenie bajtem `numer + 0x55`.
- BRIC4/5: charakterystyka 58d1 (czas, odległość [m], azymut, nachylenie [°] jako float); laser i pomiar poleceniami tekstowymi `laser`, `shot`.
- Protokoły odczytane z kodu TopoDroid (GPL). Nie sprawdzone z prawdziwymi przyrządami – test rozpoznaje tylko pakiety.

## Android (folder Android)

- `Rdzen` – zastępstwa elementów Windows; pliki z folderu `PocketTopo` są kompilowane bez kopiowania, więc poprawka w nich działa na PC i na Androidzie.
- `Aplikacja` – ekran, dotyk, Bluetooth i pliki (Android 7.0 lub nowszy).
- `Test` – porównanie z wersją PC: `Zgodnosc folder_z_kopiami folder_wynikow` oraz `Zgodnosc rdzen plik.top folder_roboczy`.
- Budowanie: `bash Android/buduj.sh -c Release` (narzędzia w `../narzedzia`, klucz podpisu w `../klucz-android`).
- Jeszcze bez: kalibracji DistoX, Toporobota, pracy w tle (usługi).
- Uruchomiona na telefonie przez użytkownika (16.12.2026); nie wszystkie funkcje sprawdzone.

## Deklinacja w DXF

- Domyślnie uwzględniona. Po odznaczeniu opcji plan i model 3D są liczone dla północy magnetycznej (`NoDeclination.cs`), bez zmian w danych.
- Ciągi obracane są o deklinację swojej tury, szkic razem z najbliższymi ciągami. Przekrój rozwinięty nie zależy od deklinacji.

## Podgląd 3D (`View3D.cs`)

- Dwa widoki tylko do oglądania: sam ciąg (kolory i pliki jak na mapie) oraz ciąg z domiarami (jak na planie, bez rysunków).
- Osie: X – wschód, Y – północ, Z – góra. Pozioma krata obejmuje całą wczytaną jaskinię (wszystkie pliki) i domyślnie leży pod najniższym punktem. W jej rogach są uchwyty: przeciągnięcie uchwytu w górę lub w dół przesuwa kratę, a okienko obok pokazuje jej wysokość (n.p.m., gdy jest punkt odniesienia ze współrzędnymi; inaczej od punktu startowego). Wysokość można też wpisać w okienku; znika ono po kliknięciu w inny punkt lub w puste miejsce (na PC także Enter/Esc). Na dole jest wielkość oczka, azymut patrzenia i pochylenie.
- Kliknięcie (dotknięcie) punktu zaznacza go kółkiem i pokazuje pod danymi widoku ten sam opis co na mapie: numer, a gdy jest punkt odniesienia, także współrzędne. Kliknięcie obok odwołuje wybór. Punkty zasłaniające się wybiera się kolejnymi kliknięciami. Końce domiarów nie są wybierane.
- PC: lewy przycisk obraca, prawy przesuwa, rolka i +/- zmieniają skalę, podwójne kliknięcie przywraca widok całości.
- Android: jeden palec obraca, dwa przybliżają i przesuwają, podwójne dotknięcie przywraca widok całości.

## Przypinanie szkicu do ciągu (`SketchFrame.cs`, `Repin.cs`)

- Każda kreska pamięta swój odcinek i układ ciągu z chwili narysowania. Po zmianie pomiarów jest liczona od nowa z pierwotnego kształtu, więc cofnięcie zmiany przywraca szkic dokładnie.
- Odcinek wybiera się sam: najbliższy początkowi kreski, z wagą czasu pomiaru. Najstarszy odcinek dostaje karę równą zasięgowi trafiania, najnowszy żadnej, więc przy kilku podobnie bliskich (nakładające się ciągi) wygrywa ostatnio zmierzony, a wyraźnie bliższy starszy dalej wygrywa. Wybrany odcinek miga.
- Ręczny wybór tylko z menu prawego przycisku (na telefonie przytrzymanie): „Przypinaj nowe kreski do odcinka …” / „Odblokuj odcinek …”. Zablokowany ma kłódkę, a na dole ekranu jest napis „Kreski przypinane do …”. Dotknięcie ciągu strzałką lub ołówkiem niczego nie blokuje.
- Narzędzie „Przypnij” (na PC także klawisz P): dotknięcie kreski, potem odcinka. Można je cofnąć.
- Gumka i „Przypnij” trafiają w dowolne miejsce kreski (dawniej tylko w jej zapamiętane punkty, których prosta kreska ma mało), w zasięgu 12 punktów ekranu na PC i 4 mm na Androidzie; wybierana jest najbliższa kreska (`Mapping.PickReach`).
- Menu planu i przekroju → „Przypnij cały szkic od nowa”: szkic wraca do pierwotnego kształtu i przypina się do obecnego ciągu. Dla starych szkiców rysowanych już po wyrównaniu pętli.
- Przekrój poprzeczny przesuwa się razem ze swoim punktem pomiarowym.
- Plik `.top`: przypięcia są za końcem dotychczasowych danych (znacznik `PIN1`). Nieruszany stary szkic zapisuje się bez nich, czyli tak jak dawniej.
- Na szkicach i w 3D z domiarami ciąg jest dwa razy grubszy od domiarów, także w innych plikach z folderu. Na mapie (bez domiarów) grubość bez zmian.
- Plik przechowuje pierwotny kształt kresek i układ ciągu, więc po ponownym otwarciu szkic wraca dokładnie (test `petle`). Oryginalny PocketTopo czyta taki plik, ale po zapisaniu w nim przypięcia znikają.

## Zamykanie pętli (`LoopSolver.cs`, `LoopForm.cs`)

- Menu → Pętla → „Błędy i metoda...” (Android: menu mapy → „Zamykanie pętli…”). Trzy metody; „Zamknij wszystko/aktualny” używa ostatnio wybranej.
- **Skręcanie** (domyślna): najmniejsze kwadraty na samych odczytach, wszystkie pętle razem. Typowe błędy: azymut 1°, nachylenie 0,3°, długość 2 cm.
- **Zakłócony odcinek:** wskazane odcinki mogą się skręcić prawie dowolnie. Program podaje, o ile trzeba skręcić każdy odcinek i jaką część błędu to wyjaśnia (od 70% „podejrzany”).
- **Dotychczasowa:** algorytm oryginału (`Loop.cs`). Rozkłada też resztę, gdy samo skręcanie nie domyka pętli.
- Poprawki nie zmieniają tabeli i, jak w oryginale, nie są zapisywane w pliku: po otwarciu pętle trzeba zamknąć ponownie.
- Test: `Zgodnosc petle folder_kopii folder_roboczy`.

## Ostrzeżenia i domiary w tabeli (`Checks.cs`, `ShotColumn.cs`)

- Pomiary tego samego ciągu (powtórzone albo wstecz, kolejne wiersze) są porównywane. Wartość niezgodna z pozostałymi ma jasnoczerwoną komórkę (długość, azymut albo nachylenie). Przy dwóch różnych pomiarach czerwone są oba, przy trzech i więcej - ten, który nie pasuje do reszty.
- Granice: Opcje → „Zgodność pomiarów...” (Android: okno Opcji → przycisk „Zgodność pomiarów…”). Długość: centymetry albo procent długości pomiaru - liczy się większa z dwóch granic (np. 5 cm lub 0,5%: przy 2 m 5 cm, przy 50 m 25 cm). Kierunek w stopniach. Domyślnie 5 cm, 0% i 1,7°, czyli jak w oryginale. Okno pokazuje przykład dla 2 m i 50 m. Te same granice decydują, które trzy pomiary łączą się w ciąg.
- Menu tabeli → „Następne ostrzeżenie”. Domiary mają ciemnoszary tekst.
- Na szkicach: menu planu/przekroju → „Domiary”: wszystkie, bieżącego punktu, ostatnie 10, ukryte. Wybrany wiersz tabeli widać zawsze.

## Deklinacja i układy współrzędnych (`Geomag.cs`, `Crs.cs`)

- Okno tury → „Oblicz deklinację...”: model IGRF-14 (lata 1980-2029, stopnie 1-10), wynik wpisuje się jako zwykła deklinacja tury. Program niczego nie liczy sam, bez polecenia.
- Położenie bierze z punktu odniesienia (gdy znany układ) albo ostatnio wpisane. Opcja „Azymuty względem siatki mapy” odejmuje zbieżność południków.
- Opcje → „Układ współrzędnych...”: PL-1992, PL-2000 (strefy 5-8), UTM. Potrzebny do KML, GPS i zbieżności. Odwzorowanie: wzory Krügera, dokładność poniżej 1 mm.
- Sprawdzenie wzorów (poza programem): współczynniki zgodne z tabelą NOAA, deklinacja różni się od WMM2020 najwyżej o 0,13°.

## Eksport (`SurveyExport.cs`, `SvgWriter.cs`)

- **Survex** (`.svx`) i **Walls** (`.srv`): tury z datą i deklinacją, punkty odniesienia jako `*fix`/`#fix`, domiary (`..` / `-`), ciągi uśrednione jak w eksporcie do Therionu.
- **Google Earth** (`.kml`): punkty odniesienia, ciąg, domiary (ukryte), kreski planu w kolorach, znaczniki. Wymaga punktu odniesienia ze współrzędnymi i układu.
- **SVG**: plan i przekrój w skali 1:N (milimetry papieru), warstwy jak w Inkscape, podziałka, strzałka północy, numery punktów, napisy i znaczniki.

## Szkic: napisy i poprawianie kresek (`TextLabel.cs`, `Change.cs`, `Strokes.cs`, `Step.cs`)

- Narzędzie „Napis” (PC: klawisz T): dotknięcie pustego miejsca dodaje napis w kolorze ostatniego ołówka, dotknięcie napisu zmienia tekst (pusty usuwa).
- Narzędzie „Popraw” (PC: klawisz E): dotknięcie wybiera kreskę, przeciągnięcie wybranej kreski wygina jej fragment (dalsze punkty coraz mniej), przeciągnięcie obok przesuwa widok. Menu (PC: prawy przycisk, Android: przytrzymanie): kolor, przesuń całą, połącz z inną kreską (najbliższymi końcami), usuń, zmień tekst. Wszystko można cofnąć.
- Plik `.top`: napisy i znaczniki są w dopisku `EXT1` na samym końcu pliku (po `PIN1`), z długością z obu stron. Bez napisów i znaczników plik jest taki jak dawniej. PocketTopo 1.372 dopisek pomija.

## Znaczniki i zdjęcia (`Notes.cs`)

- Menu punktu (mapa, plan, przekrój, tabela) → „Znacznik i zdjęcia punktu...”: niezbadane (?), do sprawdzenia (!), informacja (i), opis, zdjęcia. Znacznik to fioletowa pinezka wbita w punkt, ze znakiem rodzaju w główce i ikonką aparatu, gdy są zdjęcia (tak samo w eksporcie SVG). Idzie za punktem przy przenumerowaniu.
- Znacznik w dowolnym miejscu: menu planu lub przekroju (prawy przycisk, na telefonie przytrzymanie) → „Znacznik i zdjęcia tutaj...”. Znacznik przypina się do najbliższego odcinka ciągu: pamięta odcinek (np. 1.4 - 1.5), miejsce na nim i przesunięcie w bok, osobno na planie i na przekroju, więc po poprawce pomiarów idzie za odcinkiem.
- Przesuwanie: narzędzie „Popraw” (E), kliknięcie pinezki ją wybiera (obwódka i pogrubiony odcinek, opis na dole), przeciągnięcie przesuwa. Po puszczeniu przypina się do najbliższego odcinka; gdy to inny odcinek, przesunięcie na drugim widoku się zeruje. Prawy przycisk (przytrzymanie) na wybranej pinezce: edycja i usunięcie. Cofanie jak dla innych zmian znaczników.
- Znaczniki punktu („Znacznik i zdjęcia punktu...”) działają jak dotąd; przesunięty znacznik staje się znacznikiem odcinka i edytuje się go z menu pinezki lub z listy.
- Plik: miejsca znaczników są w bloku `NPL1` za listą znaczników w dopisku `EXT1`; jest tylko wtedy, gdy któryś znacznik stoi poza punktem. Wcześniejsza wersja 2.000 ten blok pomija (pokaże znacznik w punkcie końcowym odcinka).
- Zdjęcia są kopiowane do folderu `Pictures` obok pliku `.top` (nazwa: `plik_punkt_numer.jpg`); plik musi być zapisany. Android: aparat albo galeria, podgląd z obrotem EXIF.
- Lista: Menu → „Znaczniki i zdjęcia...”; z niej przejście do punktu.

## Widoki, cofanie, aparat, pliki

- Podwójne kliknięcie (PC) / podwójne dotknięcie (Android) dopasowuje widok do całego ciągu w tabeli, mapie, planie i przekroju (nie działa przy rysowaniu, gumce i napisie).
- Android: systemowy przycisk Wstecz cofa ostatnią zmianę; gdy nie ma czego cofać, drugie naciśnięcie chowa program. PC: boczne przyciski myszy – cofnij / ponów.
- Napis trafia w miejsce dotknięcia (położenie liczone przed otwarciem klawiatury, która zmienia rozmiar widoku).
- Rodzaj znacznika „informacja” jest pierwszy i domyślny.
- 3D: przytrzymanie (Android) lub prawy przycisk (PC) na kółku punktu – menu punktu: znacznik, pokaż w tabeli, na mapie, planie, przekroju.
- Menu kreski (narzędzie „Popraw”): „Uprość” usuwa pętelki (krótsze niż 1/3 długości) i zbędne punkty (Douglas–Peucker).
- Ikony: narzędzie napisu to mała litera „t”, gumka i usuwanie to kosz.
- Android, aparat: na Androidzie 11+ polecenie „zrób zdjęcie” trafia tylko do aparatu systemowego. Program pyta wtedy o aparat wprost (`<queries>` w manifeście), a gdy żaden nie przyjmuje polecenia, otwiera zwykły aparat i po powrocie dodaje zdjęcia zrobione w tym czasie.
- Android, okno plików: przyciski na górze – ostatni folder, pamięć telefonu, karta SD i pamięć USB (nazwy z systemu), Pobrane, Dokumenty, PocketTopo. Okno otwiera się w ostatnio używanym folderze.

## Android: rysik, gesty, obrót, GPS

- Opcje: „Szkic rysuje tylko rysik” (palec przesuwa, dłoń na ekranie nie rysuje), „Skala dwoma palcami” (wyłączona: przyciski + i − w rogu).
- Ikona kompasu w prawym górnym rogu szkicu włącza obracanie dwoma palcami (osobno plan i przekrój). Wyłączenie wraca do północy u góry. Napisy zostają poziome.
- Tabela punktów odniesienia → „Współrzędne z GPS...”: uśrednianie (dokładniejsze odczyty ważą więcej), wysokość n.p.m. z NMEA/Androida 14, zapis w wybranym układzie; można cofnąć.

## Wersja i język

- Numer wersji: 2.000 (PC: okno informacji, Android: „O programie”).
- Opcje → „Język / Language”: polski, angielski, niemiecki, francuski, hiszpański, portugalski, włoski, czeski, słowacki, węgierski, a na PC także słoweński (PC: zmiana po ponownym uruchomieniu, Android: od razu).
- Teksty nowych funkcji są w kodzie po polsku i angielsku (`Lang.T`); pozostałe języki w słownikach `PocketTopo/Jezyki/jezyk-xx.txt` (tekst angielski TAB tłumaczenie), wbudowanych w program. Okna PC mają dodatkowo pliki `PocketTopo.*.xx.resx`. Brak tłumaczenia = tekst angielski.
- Tłumaczenia zrobione z użyciem słownictwa jaskiniowego (np. de Messstrecke/Grundriss/Seitenriss, fr visée/plan/coupe, es visual/planta/alzado, it battuta/pianta/sezione, cs/sk záměra/zámera, hu szakasz/alaprajz/hosszmetszet), ale nie sprawdzone przez rodzimych użytkowników.
- Na PC przecinek wpisany w tabeli i w polach liczbowych okienek zamienia się od razu na kropkę; program przyjmuje też oba znaki niezależnie od ustawień regionalnych Windows.
