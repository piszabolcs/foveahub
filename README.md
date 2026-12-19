<div align="center">

<img src="docs/assets/logo.png" alt="FoveaHUB logo" width="460" />

**FPS, frametime és hardveradatok játék közben, GPU-adatok helyi AI-modell futtatásakor. Magától indul, magától felismeri a játékot és az AI-munkát.**

![.NET](https://img.shields.io/badge/.NET-10-512BD4?style=flat-square&logo=dotnet&logoColor=white)
![WPF](https://img.shields.io/badge/WPF-dark-0B0F14?style=flat-square&logo=windows&logoColor=22D3EE)
![Windows](https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4?style=flat-square&logo=windows11&logoColor=white)
![Languages](https://img.shields.io/badge/UI-HU%20%7C%20EN-22D3EE?style=flat-square)
![License](https://img.shields.io/badge/license-MIT-blue?style=flat-square)

[Funkciók](#funkciók) · [Képernyőképek](#képernyőképek) · [Architektúra](#architektúra) · [Telepítés](#telepítés)

</div>

> [!NOTE]
> **English summary.** FoveaHUB (formerly GameOverlay) is a Windows tray app that detects a running game on its own and shows FPS, 1% low, frametime, a frametime graph and CPU/GPU/VRAM/RAM data on a click-through card on top of it, with no injection into the game process. Every part of the card (background, border, big numbers, icons, graph, footer) can be switched off, every value can be enabled, reordered, relabelled and recoloured, and the overlay can sit on any monitor on a 3×3 grid. Sessions are recorded to CSV and can be reviewed later. It reads NVIDIA, AMD and Intel graphics cards and CPUs, and has an AI mode: when a local model runs on the GPU (Ollama, LM Studio, llama.cpp, python), the card shows GPU load, VRAM, memory bandwidth, power against the limit, throttle reason, the loaded model and the biggest VRAM users. The UI is in Hungarian and English and follows the Windows display language.

<p align="center">
  <img src="docs/screenshots/01-appearance.png" alt="Megjelenés oldal élő előnézettel" width="900" />
</p>

## A probléma

Játék közben látni akartam az FPS-t és a hőfokokat, de a meglévő eszközök ezt rosszul oldják meg. Az NVIDIA FrameView nagy, pixeles betűvel ír egy fekete dobozra, alapból minden percentilist kiír, és sokszor nem a játékot méri, hanem az asztalkezelőt (9999 FPS). Az MSI Afterburner és az RTSS párosa két külön program, nehéz beállítani, és a felülete bonyolult. Mindkettőt kézzel kell indítani, és egyik sem engedi szabadon eldönteni, mi és milyen sorrendben látsszon.

## A megoldás

A FoveaHUB a Windows-zal együtt indul a tálcán, és figyeli, melyik program renderel. Ha egy program több másodpercig a küszöb feletti FPS-sel fut, és közben a GPU is dolgozik, játéknak veszi, és megjeleníti rajta a kártyát. Több renderelő program közül az nyer, amelyik a legtöbb saját GPU-munkát végzi, így egy 60 FPS-sel futó chat-app nem veszi el az overlayt a játéktól. Az FPS-t az Intel PresentMon méri, a szenzorokat a LibreHardwareMonitor olvassa; a játék processzébe semmi nem kerül be, ezért anti-cheat szempontból is biztonságos.

A név a *fovea* szóból jön: a recehártya legélesebb pontja, ahová a szem fókuszál.

## Funkciók

- **Kártya a játék fölött.** Nagy FPS, 1% LOW és frametime, keretes frametime grafikon az aktuális értékkel, ikonos GPU / CPU / VRAM / RAM sorok, „használt / összes” memória.
- **Minden része kikapcsolható.** Háttér, keret, nagy számok, ikonok, grafikon, grafikonkeret, lábléc külön kapcsolóval; háttér nélkül körvonalas szöveg marad, közvetlenül a játékon.
- **Előbeállítások.** Alap cián, Monokróm, Borostyán, Ultra kompakt (egy sor), Klasszikus (a v1 kinézete). Csak a kinézetet állítják, a hely és a mezők maradnak.
- **32 kapcsolható mező.** FPS, frametime, 1% és 0.1% low, p99, átlag FPS, GPU/CPU terhelés, hőfok, órajel, fogyasztás, VRAM, RAM, játékidő, pontos idő, grafikon. Sorrend húzással, saját felirat és szín mezőnként.
- **Élő előnézet.** Neon, nappali és sötét mintajeleneten mutatja, hogyan fog kinézni; minden változás azonnal érvényesül.
- **Monitor és hely.** Játék közben a játék monitorán vagy egy kiválasztott monitoron, játék nélkül egy másikon vagy sehol; a helyet egy 3×3-as rácsból választod.
- **Magyar és angol felület.** A Windows nyelve szerint indul, a beállításokban újraindítás nélkül átváltható.
- **Visszanézhető játékmenetek.** Minden menet CSV-be kerül; a Munkamenetek ablak FPS- és frametime-grafikont, 1% low-t és a legnagyobb akadást mutatja.
- **AI mód.** Ha nincs játék, de egy program helyi AI-modellt futtat a GPU-n (Ollama, LM Studio, llama.cpp, python…), a kártya AI nézetre vált: GPU-terhelés grafikonnal, VRAM, memóriasávszél (szövegmodellnél ez a szűk keresztmetszet), fogyasztás a limithez képest, mi fogja vissza az órajelet, betöltött modell és hogy mennyi van belőle a GPU-n, a legtöbb VRAM-ot foglaló programok, az AI-munkamenet hossza és energiája (Wh). Az AI kártyának saját monitora, helye, mezői és kinézete van, a Megjelenés és a Mezők oldalon a „Játék kártya / AI kártya” kapcsolóval állítható.
- **Bármilyen GPU és processzor.** NVIDIA, AMD és Intel (Arc is) kártyák, Intel (P/E magos is) és AMD processzorok; több kártyánál kiválasztható, melyiket mutassa. A folyamatonkénti VRAM a Windows saját GPU-számlálóiból jön, gyártótól függetlenül.
- **Indulás UAC ablak nélkül.** Ütemezett feladat emelt joggal, tálcaikon állapottal, globális gyorsbillentyű (alapból Ctrl+Shift+F10).

## Képernyőképek

<table>
  <tr>
    <td align="center" width="50%"><img src="docs/screenshots/03-overlay-card.png" alt="A kártya" /><br/><sub>Az alap kártya világos és sötét háttéren</sub></td>
    <td align="center" width="50%"><img src="docs/screenshots/04-overlay-no-background.png" alt="Háttér nélkül" /><br/><sub>Ugyanez háttérpanel nélkül, körvonalas szöveggel</sub></td>
  </tr>
  <tr>
    <td align="center" width="50%"><img src="docs/screenshots/09-preset-amber.png" alt="Borostyán" /><br/><sub>Borostyán előbeállítás</sub></td>
    <td align="center" width="50%"><img src="docs/screenshots/10-preset-compact.png" alt="Ultra kompakt" /><br/><sub>Ultra kompakt: minden egy sorban</sub></td>
  </tr>
  <tr>
    <td align="center" width="50%"><img src="docs/screenshots/02-sessions.png" alt="Munkamenetek" /><br/><sub>Munkamenet visszanézése (demó adat)</sub></td>
    <td align="center" width="50%"><img src="docs/screenshots/06-overview.png" alt="Áttekintés" /><br/><sub>Áttekintés: játék, FPS, hőfokok, mérések állapota</sub></td>
  </tr>
  <tr>
    <td align="center" width="50%"><img src="docs/screenshots/08-fields.png" alt="Mezők" /><br/><sub>Mezők: be/ki, sorrend, felirat, szín</sub></td>
    <td align="center" width="50%"><img src="docs/screenshots/07-english.png" alt="English UI" /><br/><sub>Angol felület</sub></td>
  </tr>
  <tr>
    <td align="center" width="50%"><img src="docs/screenshots/11-ai-card.png" alt="AI mód" /><br/><sub>AI mód: qwen3:8b fut Ollamában (élő mérés mintaadatokkal)</sub></td>
    <td align="center" width="50%"><img src="docs/screenshots/12-ai-settings.png" alt="AI beállítások" /><br/><sub>AI mód beállításai, élő állapottal</sub></td>
  </tr>
</table>

## Architektúra

```mermaid
flowchart LR
  subgraph L1["Adatgyűjtés"]
    PM["PresentMon.exe<br/>(ETW, CSV stdout)"]
    LHM["LibreHardwareMonitor<br/>NVIDIA / AMD / Intel"]
    NVML["nvml.dll<br/>limit, fojtás"]
    PDH["Windows GPU-számlálók<br/>VRAM programonként"]
    MS["Ollama / LM Studio<br/>127.0.0.1"]
  end
  subgraph L2["Felismerés"]
    AGG["FrameAggregator<br/>10 mp puffer"]
    DET["GameDetector<br/>Idle / Active"]
    AI["AiDetector<br/>AI mód"]
    MB["OverlayModelBuilder<br/>4 Hz"]
  end
  subgraph L3["Megjelenítés"]
    OV["Overlay kártya<br/>kattintás-átengedő"]
    UI["Beállítások,<br/>Munkamenetek"]
    LOC["Loc<br/>HU / EN"]
  end
  subgraph L4["Tárolás"]
    SET["settings.json"]
    CSV["sessions/*.csv"]
  end
  PM --> AGG --> DET --> MB --> OV
  LHM --> DET
  LHM --> MB
  NVML --> MB
  PDH --> AI
  MS --> AI
  AI --> MB
  AGG --> CSV
  SET --> DET
  SET --> OV
  UI --> SET
  CSV --> UI
  LOC --> UI
```

A PresentMon külön processzben fut, a kimenetét egy háttérszál olvassa és képkockánként a gyűjtőbe teszi; a szenzorokat egy időzítő másodpercenként frissíti. A felismerés és a kiírás negyed másodpercenként fut a UI szálon, az overlay csak rajzol. A beállítás mentésekor minden réteg újraindítás nélkül átveszi az új értékeket, a nyelvváltás az összes nyitott ablakot azonnal frissíti.

## Technológiák

| Réteg | Technológia |
|---|---|
| Nyelv, futtatókörnyezet | C#, .NET 10 (self-contained) |
| UI | WPF, saját sötét téma, saját rajzolású overlay és grafikonok |
| FPS mérés | Intel PresentMon 2.6 (mellékelve) |
| Szenzorok | LibreHardwareMonitorLib 0.9.6 (NVIDIA, AMD, Intel), PawnIO driver |
| GPU-részletek, AI | NVML (nvml.dll, P/Invoke), Windows PDH GPU-számlálók, Ollama és LM Studio helyi API |
| Tálcaikon | H.NotifyIcon.Wpf |
| Beállítások | System.Text.Json |
| Indítás, telepítés | Windows Feladatütemező, Inno Setup 6 (magyar és angol) |
| Tesztek | xUnit |

## Telepítés

Előfeltételek: Windows 10 22H2 vagy Windows 11 x64. Forrásból építéshez .NET 10 SDK és Inno Setup 6.

1. Telepítő építése:
   ```powershell
   .\build.ps1
   ```
   Lefuttatja a teszteket, elkészíti a self-contained buildet, és létrehozza az `installer\Output\FoveaHUB-Setup-<verzió>.exe` fájlt.
2. Futtasd a telepítőt. Létrehozza az ütemezett feladatot, és ha hiányzik, felajánlja a PawnIO driver telepítését (a CPU-hőfokhoz kell). Ha a régi GameOverlay 1.x fut, lecseréli: a beállításokat és a munkameneteket az app az első indításkor átmásolja.
3. Csak a build, telepítő nélkül:
   ```powershell
   .\build.ps1 -NoInstaller
   .\publish\FoveaHUB.exe
   ```

## Használat

1. Indíts el egy játékot borderless vagy ablakos módban. Kb. 5 másodperc múlva megjelenik a kártya.
2. Kattints a tálcaikonra a beállításokhoz. A **Megjelenés** oldalon válassz előbeállítást, vagy kapcsold ki, ami nem kell; a **Mezők** oldalon pipáld be és rendezd sorba az értékeket.
3. Ha filmnézés közben zavar a kiírás, a **Megjelenés** oldalon a „Monitor játék nélkül” menüben tedd át egy másik monitorra, vagy kapcsold ki.
4. Ha egy játékot nem ismer fel, a **Játékfelismerés** oldalon a futó programok listájából tedd fehérlistára.
5. Játék után a **Munkamenetek** ablakban visszanézheted az FPS-t és a beakadásokat.
6. Ha helyi modellt futtatsz (pl. `ollama run qwen3:8b`), a kártya pár másodperc múlva AI nézetre vált. A küszöböket és az AI-programok listáját a **Játékfelismerés** oldalon, az AI mezőket a **Mezők** oldalon állíthatod; több videokártyánál az **Általános** oldalon választhatod ki, melyiket mutassa.

Fejlesztői kapcsolók: `--no-elevate`, `--data-dir <mappa>`, `--diag <fájl>`, `--snapshot <mappa>`, `--ui-snapshot <mappa> [mp]`, `--export-icons <mappa>`.

## Mappaszerkezet

```text
FoveaHUB/
├── src/FoveaHUB/
│   ├── Collection/      # PresentMon, szenzorok (gyártónként), NVML, GPU-számlálók, modellszerverek
│   ├── Detection/       # statisztika, játék- és AI-felismerés, overlay-modell
│   ├── Overlay/         # átlátszó ablak, kártya rajzolása, monitorok
│   ├── Settings/        # beállítások, mezőkatalógus, előbeállítások, tálca
│   ├── Logging/         # munkamenet-rögzítés CSV-be
│   ├── Startup/         # ütemezett feladat, újraindítás összeomlás után
│   ├── Infrastructure/  # nyelv (Loc, Strings), adatköltöztetés, napló
│   ├── UI/              # beállítások, munkamenetek, téma, logó
│   └── tools/           # PresentMon.exe és licence
├── tests/               # xUnit tesztek
├── installer/           # Inno Setup szkript
├── docs/                # logó, képernyőképek
└── build.ps1            # teszt, publish, telepítő
```

## Tervek

- [ ] Játékonkénti profilok (külön pozíció, szín, mezők)
- [ ] Figyelmeztető színek küszöb felett (pl. 90 °C)
- [ ] Ventilátor-fordulatszámok
- [ ] Munkamenetek összehasonlítása egy grafikonon

## Licenc

MIT, lásd [LICENSE](LICENSE). A harmadik féltől származó összetevők licencei: [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).

---

<div align="center">
<sub>Készítette: Pintér Szabolcs · <a href="https://github.com/piszabolcs">GitHub</a> · <a href="https://www.linkedin.com/in/piszabolcs">LinkedIn</a></sub>
</div>
