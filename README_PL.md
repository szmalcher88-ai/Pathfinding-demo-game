# Tower of Babel

## O co chodzi w grze

Grasz jako **siła chaosu** walcząca z autonomiczną kolonią sztucznej inteligencji, która buduje wieżę sięgającą nieba. Ty nie budujesz — niszczysz, sabotujesz, stawiasz przeszkody. Kolonia uczy się z każdego twojego ruchu i próbuje dokończyć wieżę zanim skończy się czas.

Mecz trwa **10 minut**. Wygrywasz, jeśli przez ten czas kolonia nie zdoła zbudować wieży do wymaganego piętra. Przegrywasz, jeśli zdoła.

## Jak się gra — twoje zdolności

Masz do dyspozycji **energię**, która odnawia się w czasie. Szybciej regeneruje się, gdy w kolonii jest więcej aktywnych agentów (im bardziej produktywna kolonia, tym więcej masz siły, żeby im przeszkadzać).

| Zdolność              | Co robi                                                                                               | Koszt energii |
|-----------------------|-------------------------------------------------------------------------------------------------------|---------------|
| **Kliknięcie**        | Niszczy jeden blok wieży. Nie możesz niszczyć najniższego poziomu (fundamentów).                      | Mały          |
| **Trzęsienie ziemi**  | Niszczy wiele bloków naraz w wybranym obszarze. Kinematyczny efekt, drżenie kamery, chwianie się wieży. Część zniszczonych bloków zamienia się w gruz — kolonia może go podnieść zamiast kopać nowe surowce. | Duży          |
| **Skupisko przeszkód**| Rozrzuca 4–8 blokujących kostek wokół kursora. Blokują ścieżki agentom na ok. 45 sekund.              | Mały          |
| **Bariera**           | Stawia prostą ścianę z 5 bloków, prostopadłą do wieży. Tworzy mur trudny do obejścia.                 | Średni        |
| **Ruchomy labirynt**  | Tworzy pole, w którym bloki losowo wyskakują i chowają się w ziemi. Wygląda jak żywy, zmienny labirynt — agenci muszą ciągle znajdować nową drogę. Trwa 30 sekund. | Bardzo mały   |

Między stawianiem przeszkód jest krótki cooldown. Naraz możesz mieć aktywne maksymalnie 20 przeszkód.

## Jak działa kolonia (AI)

To nie jest skryptowany przeciwnik. Kolonia ma **sześć współpracujących warstw inteligencji**, które razem dają zachowanie wyglądające jak prawdziwe planowanie.

### 1. Mózg kolonii — wybiera strategię

Co 15 sekund "mózg" kolonii decyduje, jak ma się zachowywać przez kolejny odcinek: czy grać zachowawczo (ostrożni agenci, stabilne budowanie), zrównoważenie, czy agresywnie (więcej agentów w terenie, szybciej, ryzykowniej).

Podejmuje decyzje metodą prób i błędów — sprawdza, która strategia ostatnio przyniosła najlepszy efekt (postęp budowy wieży + skuteczność dostaw surowców), i coraz częściej wybiera to, co działa. To nie jest sztywny skrypt — kolonia potrafi zmienić styl gry w połowie meczu, jeśli twoja taktyka ją do tego zmusi.

### 2. Adaptacja po trzęsieniach — kolonia uczy się twoich ataków

Kolonia liczy, ile razy użyłeś trzęsienia ziemi. Ma **trzy fazy reakcji**:

- **Spokój (0–2 trzęsień):** normalne tempo pracy. Kolonia traktuje to jako wypadek.
- **Przyspieszenie (3–4 trzęsień):** "To nie przypadek — ktoś nas atakuje." Kolonia wysyła robotników do napraw szybciej (chwilowe przyspieszenie o 25 %), a agenci chętniej podnoszą gruz po zniszczeniach zamiast kopać nowe surowce.
- **Trwała adaptacja (5+ trzęsień):** "To wojna." Kolonia pracuje na stałe szybciej (+10 %), a po każdym kolejnym trzęsieniu dodatkowo szybciej na krótką chwilę (+50 %). Obsesyjnie zbiera gruz — nie daje ci zmarnować ani jednego zniszczonego bloku.

Ta adaptacja jest **permanentna w danym meczu**. Im częściej uderzasz tym samym sposobem, tym mniej to robi wrażenie na kolonii.

### 3. System ciśnienia — kolonia wysyła ekipę rozbiórkową

Kolonia stale mierzy, jak bardzo twoje przeszkody utrudniają jej pracę. Wskaźnik "ciśnienia" rośnie, gdy:

- Dużo twoich przeszkód leży blisko siebie,
- Przeszkody są blisko wieży,
- Agenci utknęli i wpadają na siebie próbując je obejść.

Gdy ciśnienie przekracza próg alarmowy, kolonia **sama buduje wysunięty posterunek** — małą trzypiętrową strukturę w pewnej odległości od wieży. Budowa trwa 12–18 sekund, potrzebuje 26 bloków. Posterunek jest niezniszczalny.

Z posterunku wyjeżdżają **jednostki rozbiórkowe** — do 3 naraz, co 5 sekund. Każda wybiera twoją przeszkodę, dochodzi do niej, rozwala ją w 3–6 sekund i szuka następnej. Wybierają sprytnie: najpierw te blisko wieży i te, które stoją najdłużej.

Dopóki ciśnienie jest wysokie, kolonia nie odpuści. Musisz albo zmienić taktykę, albo stawiać tak szybko, że nie nadążą sprzątać.

### 4. Zachowanie pojedynczego agenta

Na mapie jest **156 agentów** podzielonych na trzy role:

- **Budowniczowie (60 %)** — ich praca to kłaść bloki na wieży.
- **Kurierzy (30 %)** — noszą surowce od źródeł do wieży.
- **Zwiadowcy (10 %)** — penetrują mapę, znajdują nowe zasoby i skróty.

Każdy agent chodzi przez powtarzalny cykl: szukaj zadania → idź po surowiec → złap go → zanieś na plac budowy → połóż blok → wróć. Jeśli utknie (zablokowana droga, zbyt długo bez ruchu), wchodzi w stan "zablokowany" i próbuje od nowa.

### 5. Nawigacja — agenci wybierają trasy jak gracze

Zamiast jednego sztywnego algorytmu szukania drogi, kolonia ma **pięć różnych "trybów nawigacji"** i dla każdej prośby o trasę wybiera ten, który ostatnio najlepiej sprawdził się w podobnej sytuacji (zatłoczenie, dystans, liczba przeszkód w okolicy, jak wysoko trzeba wejść). Szybkie trasy są nagradzane, wolne — zapamiętywane jako kiepskie. Z czasem kolonia robi się coraz lepsza w nawigowaniu po twoich przeszkodach.

### 6. Mapa doświadczenia — kolonia pamięta trudne miejsca

Wyobraź sobie mapę ciepła: miejsca, w których agenci często utykali, w których szukanie drogi długo trwało, w których wiele prób zawiodło — są zaznaczone jako "drogie". Przy kolejnych próbach szukania drogi agenci omijają te miejsca z daleka, nawet jeśli teoretycznie byłoby tam krócej.

Ta mapa **sama się zapomina** — co kilka sekund "odparowuje" i rozmywa się. Dzięki temu kolonia nie zostaje na stałe uprzedzona do jakiegoś obszaru. Jeśli usuniesz przeszkody, po chwili agenci znów tam wejdą.

## Jak kolonia reaguje na ciebie — pełny obraz

Wszystkie sześć warstw pracuje jednocześnie:

- Ty klikasz → niszczysz blok.
- Wskaźnik ciśnienia rośnie → kolonia buduje posterunek → jednostki rozbiórkowe czyszczą twoje przeszkody.
- Ty stawiasz labirynt → agenci zaczynają omijać ten obszar (mapa doświadczenia się aktualizuje) → tryb nawigacji się zmienia → mózg kolonii widzi, że tempo dostaw spadło → na następną rundę wybiera bardziej agresywną strategię (więcej agentów, szybciej).
- Ty używasz trzęsienia ziemi kolejny raz → adaptacja przechodzi w fazę 2 → kolonia buduje szybciej niż zwykle, chodzi szybciej, zbiera gruz zamiast kopać nowe zasoby → twój atak paradoksalnie **dostarczył im materiałów**.

To jest cały kręgosłup rozgrywki: **każdy twój ruch coś uczy kolonię**. Nie możesz wygrać jedną taktyką — musisz ciągle zmieniać styl, czasem być przewidywalny, a potem zaskoczyć.

## Jak grać dobrze — kilka zasad kciuka

- **Nie spamuj trzęsień ziemi.** Po 5. kolonia jest trwale przyspieszona i zbiera gruz — karzesz się sam.
- **Mieszaj typy przeszkód.** Sam labirynt kolonia rozwiąże nawigacyjnie. Sam mur obejdzie. Razem — chaos.
- **Oszczędzaj na wczesne minuty i atakuj pod koniec.** Kolonia dłużej adaptuje się, gdy pierwsze ataki przychodzą późno.
- **Obserwuj posterunek.** Jeśli kolonia go postawi, twoje przeszkody mają krótki okres użyteczny. Graj inaczej.
- **Niszczenie produktywnych agentów daje ci więcej energii.** Celuj w tłum, nie w pusty kąt.

Powodzenia. Kolonia nie śpi.
