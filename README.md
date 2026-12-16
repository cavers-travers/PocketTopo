# PocketTopo (wersja rozwojowa)

Kod źródłowy odtworzony dekompilatorem ILSpy 11.3 z PocketTopo 1.372 (autor oryginału: Beat Heeb).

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

## Android (folder Android)

- `Rdzen` – zastępstwa elementów Windows; pliki z folderu `PocketTopo` są kompilowane bez kopiowania, więc poprawka w nich działa na PC i na Androidzie.
- `Aplikacja` – ekran, dotyk, Bluetooth i pliki (Android 7.0 lub nowszy).
- `Test` – porównanie z wersją PC: `Zgodnosc folder_z_kopiami folder_wynikow` oraz `Zgodnosc rdzen plik.top folder_roboczy`.
- Budowanie: `bash Android/buduj.sh -c Release` (narzędzia w `../narzedzia`, klucz podpisu w `../klucz-android`).
- Jeszcze bez: kalibracji DistoX, Toporobota, pracy w tle (usługi).
- Nie uruchomiono jeszcze na telefonie.
