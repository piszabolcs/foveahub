<div align="center">

<img src="docs/assets/logo.png" alt="GameOverlay logo" width="120" />

# GameOverlay

**FPS, frametime és hardveradatok játék közben: magától indul, magától felismeri a játékot**

![.NET](https://img.shields.io/badge/.NET-10-512BD4?style=flat-square&logo=dotnet&logoColor=white)
![WPF](https://img.shields.io/badge/WPF-Fluent%20dark-0078D4?style=flat-square&logo=windows&logoColor=white)
![Windows](https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4?style=flat-square&logo=windows11&logoColor=white)
![Status](https://img.shields.io/badge/status-active-2EA44F?style=flat-square)
![License](https://img.shields.io/badge/license-MIT-blue?style=flat-square)

[Funkciók](#funkciók) · [Képernyőképek](#képernyőképek) · [Architektúra](#architektúra) · [Telepítés](#telepítés)

</div>

> [!NOTE]
> **English summary.** GameOverlay is a Windows tray app that detects a running game on its own and draws FPS, 1% low, frametime and CPU/GPU/RAM load and temperatures as outlined, click-through text on top of it, with no injection into the game process. Every value can be switched on or off, reordered, relabelled and recoloured, and each game session is recorded to CSV and can be reviewed later with FPS and frametime charts. It replaces the FrameView or Afterburner + RTSS combo with one self-starting program that uses about 0.7% CPU.

<p align="center">
  <img src="docs/screenshots/01-main.png" alt="Beállítások élő előnézettel" width="900" />
</p>

## A probléma

Játék közben látni akartam az FPS-t és a hőfokokat, de a meglévő eszközök ezt rosszul oldják meg. Az NVIDIA FrameView nagy, pixeles betűvel ír egy fekete dobozra, alapból minden percentilist kiír, és sokszor nem a játékot méri, hanem az asztalkezelőt (9999 FPS). Az MSI Afterburner és az RTSS párosa két külön program, nehéz beállítani, és a felülete bonyolult. Mindkettőt kézzel kell indítani, és egyik sem engedi szabadon eldönteni, mi és milyen sorrendben látsszon.

## A megoldás

A GameOverlay a Windows-zal együtt indul a tálcán, és figyeli, melyik program renderel. Ha egy program több másodpercig a küszöb feletti FPS-sel fut, és közben a GPU is dolgozik, játéknak veszi, és erős színre vált. Több renderelő program közül az nyer, amelyik a legtöbb saját GPU-munkát végzi, így egy 60 FPS-sel futó chat-app nem veszi el az overlayt a játéktól. Az FPS-t az Intel PresentMon méri, a szenzorokat a LibreHardwareMonitor olvassa; a játék processzébe semmi nem kerül be, ezért anti-cheat szempontból is biztonságos.

## Funkciók

- **Automatikus játékfelismerés.** Fehér- és feketelista, plusz egy beépített lista böngészőkről, launcherekről és rendszerfolyamatokról.
- **24 kapcsolható mező.** FPS, frametime, 1% és 0.1% low, p99, átlag FPS, GPU/CPU terhelés, hőfok, órajel, fogyasztás, VRAM, RAM, játékidő, pontos idő, frametime grafikon.
- **Teljes testreszabás élő előnézettel.** Sorrend húzással, saját felirat és szín mezőnként, betűtípus, méret, vastagság, körvonal, átlátszóság, sarok és eltolás. Minden azonnal érvényesül.
- **Nem ugráló kiírás.** Az értékek fix szélességű cellákban, jobbra igazítva állnak, a szöveg háttér nélküli és körvonalas, világos és sötét háttéren is olvasható.
- **Visszanézhető játékmenetek.** Minden menet CSV-be kerül (másodpercenkénti értékek és képkockánkénti frametime); a Munkamenetek ablak FPS- és frametime-grafikont, 1% low-t és a legnagyobb akadást mutatja.
- **Monitor és hely szabadon.** Játék közben a játék monitorán vagy egy kiválasztott monitoron, játék nélkül egy másikon vagy sehol; a helyet egy 3×3-as rácsból választod. Kattintást átenged, nem veszi el a fókuszt, és két eltérő nagyítású monitoron is pontosan illeszkedik.
- **Indulás UAC ablak nélkül.** Ütemezett feladat emelt joggal; tálcaikon állapotszínnel, globális gyorsbillentyű (alapból Ctrl+Shift+F10).
- **Kis erőforrásigény.** Mérve 144 FPS-es terhelés mellett: az app 0,7% CPU, a PresentMon 0,08% CPU.

## Képernyőképek

<table>
  <tr>
    <td align="center" width="50%"><img src="docs/screenshots/03-overlay-all-fields.png" alt="Overlay minden mezővel" /><br/><sub>Overlay minden mezővel, világos és sötét háttéren</sub></td>
    <td align="center" width="50%"><img src="docs/screenshots/04-overlay-custom.png" alt="Egyedi stílus" /><br/><sub>Nagyobb betű, saját szín, egy mező külön színnel, grafikon</sub></td>
  </tr>
  <tr>
    <td align="center" width="50%"><img src="docs/screenshots/02-sessions.png" alt="Munkamenetek" /><br/><sub>Munkamenet visszanézése: FPS és frametime grafikon</sub></td>
    <td align="center" width="50%"><img src="docs/screenshots/05-detection.png" alt="Játékfelismerés" /><br/><sub>Játékfelismerés: küszöbök, fehér- és feketelista</sub></td>
  </tr>
  <tr>
    <td align="center" width="50%"><img src="docs/screenshots/06-general.png" alt="Általános" /><br/><sub>Gyorsbillentyű, indítás, állapot</sub></td>
    <td align="center" width="50%"><img src="docs/screenshots/07-monitor-position.png" alt="Monitor és hely" /><br/><sub>Monitorválasztás játék közben és nélküle, 3×3-as hely</sub></td>
  </tr>
</table>

## Architektúra

```mermaid
flowchart LR
  subgraph L1["Adatgyűjtés"]
    PM["PresentMon.exe<br/>(ETW, CSV stdout)"]
    LHM["LibreHardwareMonitor<br/>(+ PawnIO driver)"]
  end
  subgraph L2["Felismerés"]
    AGG["FrameAggregator<br/>10 mp puffer"]
    DET["GameDetector<br/>Idle / Active"]
    MB["OverlayModelBuilder<br/>4 Hz"]
  end
  subgraph L3["Megjelenítés"]
    OV["Overlay ablak<br/>kattintás-átengedő"]
    UI["Beállítások,<br/>Munkamenetek"]
  end
  subgraph L4["Tárolás"]
    SET["settings.json"]
    CSV["sessions/*.csv"]
  end
  PM --> AGG --> DET --> MB --> OV
  LHM --> DET
  LHM --> MB
  AGG --> CSV
  SET --> DET
  SET --> OV
  UI --> SET
  CSV --> UI
```

A PresentMon külön processzben fut, a kimenetét egy háttérszál olvassa és képkockánként a gyűjtőbe teszi; a szenzorokat egy időzítő másodpercenként frissíti. A felismerés és a kiírás negyed másodpercenként fut a UI szálon, az overlay csak rajzol. A beállítás mentésekor minden réteg újraindítás nélkül átveszi az új értékeket, a munkamenet-író saját háttérszálon dolgozik.

## Technológiák

| Réteg | Technológia |
|---|---|
| Nyelv, futtatókörnyezet | C#, .NET 10 (self-contained) |
| UI | WPF, Fluent dark téma, saját rajzolású overlay és grafikonok |
| FPS mérés | Intel PresentMon 2.6 (mellékelve) |
| Szenzorok | LibreHardwareMonitorLib 0.9.6, PawnIO driver |
| Tálcaikon | H.NotifyIcon.Wpf |
| Beállítások | System.Text.Json |
| Indítás, telepítés | Windows Feladatütemező, Inno Setup 6 |
| Tesztek | xUnit |

## Telepítés

Előfeltételek: Windows 10 22H2 vagy Windows 11 x64. Forrásból építéshez .NET 10 SDK és Inno Setup 6.

1. Telepítő építése:
   ```powershell
   .\build.ps1
   ```
   Lefuttatja a teszteket, elkészíti a self-contained buildet, és létrehozza az `installer\Output\GameOverlay-Setup-<verzió>.exe` fájlt.
2. Futtasd a telepítőt. Létrehozza az ütemezett feladatot, és ha hiányzik, felajánlja a PawnIO driver telepítését (a CPU-hőfokhoz kell).
3. Csak a build, telepítő nélkül:
   ```powershell
   .\build.ps1 -NoInstaller
   .\publish\GameOverlay.exe
   ```

## Használat

1. Indíts el egy játékot borderless vagy ablakos módban. Kb. 5 másodperc múlva az overlay erős színre vált.
2. Kattints a tálcaikonra a beállításokhoz: pipáld be, ami kell, és rendezd sorba. Az előnézet és az overlay azonnal frissül.
3. Ha filmnézés közben zavar a halvány kiírás, a **Megjelenés** fülön a „Monitor játék nélkül” menüben tedd át egy másik monitorra, vagy kapcsold ki. Az **Azonosítás** gomb megmutatja, melyik monitor melyik.
4. Ha egy játékot nem ismer fel, a **Játékfelismerés** fülön a futó programok listájából tedd fehérlistára.
5. Játék után a tálcamenü **Munkamenetek** pontjában visszanézheted az FPS-t és a beakadásokat.

Fejlesztői kapcsolók: `--no-elevate`, `--data-dir <mappa>`, `--diag <fájl>`, `--snapshot <mappa>`, `--ui-snapshot <mappa> [mp]`.

## Mappaszerkezet

```text
GameOverlay/
├── src/GameOverlay/
│   ├── Collection/      # PresentMon és szenzorok olvasása
│   ├── Detection/       # statisztika, játékfelismerés, overlay-modell
│   ├── Overlay/         # átlátszó ablak és körvonalas rajzolás
│   ├── Settings/        # beállítások, mezőkatalógus, tálca, gyorsbillentyű
│   ├── Logging/         # munkamenet-rögzítés CSV-be
│   ├── Startup/         # ütemezett feladat
│   ├── UI/              # beállítások, munkamenetek, névjegy
│   └── tools/           # PresentMon.exe és licence
├── tests/               # xUnit tesztek
├── installer/           # Inno Setup szkript
├── docs/                # logó, képernyőképek
└── build.ps1            # teszt, publish, telepítő
```

## Tervek

- [ ] Játékonkénti profilok (külön pozíció, szín, mezők)
- [ ] Ventilátor-fordulatszámok
- [ ] Kisebb memóriaigény (a working set most kb. 190 MB, a saját memória 124 MB)
- [ ] Munkamenetek összehasonlítása egy grafikonon

## Licenc

MIT, lásd [LICENSE](LICENSE). A harmadik féltől származó összetevők licencei: [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).

---

<div align="center">
<sub>Készítette: Pintér Szabolcs · <a href="https://github.com/piszabolcs">GitHub</a> · <a href="https://www.linkedin.com/in/piszabolcs">LinkedIn</a></sub>
</div>
