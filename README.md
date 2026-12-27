# PanelPilot

[![Windows x64](https://github.com/SebLeitner/PanelPilot/actions/workflows/windows.yml/badge.svg)](https://github.com/SebLeitner/PanelPilot/actions/workflows/windows.yml)

PanelPilot öffnet deine Webpanels in Firefox im Vollbild. Oben bleibt eine schmale Leiste mit den Namen aus deiner Konfiguration. Tippe auf einen Namen, um das Panel zu wechseln. Die übrigen Seiten bleiben geöffnet. Es gibt keine Adressleiste, Suche oder Schaltfläche für neue Tabs.

## PanelPilot 0.5.0 · Flugplanung

PanelPilot schließen und die neue PanelPilot.exe im bisherigen Programmordner einsetzen. Die eigene panels.json und das Firefox-Profil bleiben erhalten. WorldTourPilot kann im Modus strict bleiben. Fehlt das SimBrief-Panel oder ist es zu eng eingeschränkt, einmal SimBrief-einrichten.cmd im selben Ordner ausführen und PanelPilot neu starten. Vor dem ersten Planen bei SimBrief anmelden.

Bei „In SimBrief planen“ wechselt PanelPilot zum ersten passenden SimBrief-Panel. Die Adresse einschließlich Flugzeugprofil, Kennung, Treibstoff und gegebenenfalls Start und Ziel bleibt erhalten. Das gilt auch für freie Flüge. Über die Leiste kommst du zur bisherigen Etappe zurück. Ein neuer Planungslink ersetzt die aktuelle Seite im SimBrief-Panel. Sichere offene Änderungen dort vorher.

Die Weiterleitung gilt für direkt angeklickte HTTPS-Links auf dispatch.simbrief.com/options/custom sowie neue Fenster für charts.navigraph.com mit passendem Charts-Panel. Panelnamen sind frei wählbar. Das Ziel muss den Link nach seinen eigenen Regeln erlauben. Ist noch ein Anmeldefenster offen, wird es zuerst aktiviert. Nach der Anmeldung den Planungslink erneut anklicken.

## In einer Minute ausprobieren

1. Installiere die aktuelle [Desktopversion von Mozilla Firefox](https://www.mozilla.org/de/firefox/new/) unter Windows 10 oder 11 (x64).
2. Öffne [Windows x64 in GitHub Actions](https://github.com/SebLeitner/PanelPilot/actions/workflows/windows.yml). Wähle den letzten erfolgreichen Lauf auf `main` und lade unter **Artifacts** das Paket **PanelPilot-win-x64** herunter. Melde dich dafür bei GitHub an.
3. Entpacke die ZIP vollständig und starte `PanelPilot.exe`. Die .NET-Laufzeit ist enthalten. Die EXE ist nicht digital signiert.
4. Starte die Stoppuhr in der Borduhr. Wechsle zum Notizblock, tippe etwas ein und wechsle zurück. Beide Beispielseiten laufen lokal und benötigen keinen Simulator.

Mit **↻** öffnest du die konfigurierte Startadresse des gewählten Panels erneut. **×** rechts oben fragt vor dem Beenden nach. **Alt+F4** schließt das Fenster ebenfalls. Nicht gespeicherte Eingaben gehen beim Neuladen oder Beenden verloren.

## Navigraph Charts und SimBrief einrichten

Version 0.4.0 öffnet [Navigraph Charts](https://charts.navigraph.com/) und [SimBrief](https://www.simbrief.com/home/) als getrennte Firefox-Tabs in der oberen Leiste. Beide verwenden das eigene PanelPilot-Profil. Der Zugriff auf Charts hängt von deinem Navigraph-Konto ab.

1. Beende PanelPilot und entpacke das ZIP in einen separaten Ordner. Bei einem Update kopierst du **PanelPilot.exe**, **Navigraph-einrichten.cmd** und **Passwoerter-verwalten.cmd** in deinen bisherigen Programmordner. Behalte deine eigene `panels.json` und eine eventuell vorhandene `SimConnect.dll`.
2. Starte dort **Navigraph-einrichten.cmd**. Wähle **Ja** für die Firefox-Passwortverwaltung mit automatischem Ausfüllen oder **Nein** für die reine Sitzungsspeicherung. **Abbrechen** lässt alles unverändert.
3. Starte **PanelPilot.exe** und melde dich im gewünschten Panel über Navigraph an. Bestätige **Speichern** in Firefox, wenn du den Zugang behalten möchtest. Falls du schon angemeldet bist, fragt Firefox erst wieder bei einer Anmeldung mit Passwort.
4. Über die Leiste wechselst du zwischen Charts und SimBrief. Die zweite Seite kann erneut eine Bestätigung, ein Passwort oder einen zweiten Faktor verlangen.

Die Einrichtung sichert die bisherige Datei vor einer Änderung als `panels.json.<Zeitstempel>.bak`. Sie ergänzt fehlende Panels und behält Namen, eigene Startpfade, Reihenfolge, weitere Freigaben und Monitorwahl bei. Das Charts-Panel erlaubt HTTPS auf `navigraph.com` und dessen Subdomains. Das SimBrief-Panel erlaubt zusätzlich HTTPS auf `simbrief.com` und dessen Subdomains. Beide verwenden den Modus `domain`. Die vollständige Vorlage steht in [panels.navigraph.json](panels.navigraph.json).

Willst du nur SimBrief hinzufügen, verwende **SimBrief-einrichten.cmd**. Dieser Helfer aktiviert die Sitzungsspeicherung und behält bestehende Einstellungen zur Passwortverwaltung bei. Eine einzelne Paneldefinition kannst du auch aus [panels.simbrief.json](panels.simbrief.json) übernehmen.

Zeigt die Leiste **Gesperrt**, halte den Mauszeiger über das Panel. Der Hinweis nennt das blockierte Ziel ohne Pfad und Anmeldeparameter. Prüfe das Ziel, bevor du es freigibst.

## Passwörter verwalten

Schließe PanelPilot und starte **Passwoerter-verwalten.cmd** im selben Ordner. Der Helfer öffnet die [Firefox-Passwortverwaltung](https://support.mozilla.org/de/kb/verwalten-zugangsdaten-firefox-passwortverwaltung) des PanelPilot-Profils ohne WebDriver. Beim ersten Start kann Firefox zunächst seine Einrichtungsseite mit den Optionen für Diagnosedaten zeigen. Danach kannst du Einträge hinzufügen, ändern oder löschen. Schließe die Verwaltung mit **Alt+F4**, bevor du PanelPilot neu startest.

Die drei Schalter gelten gemeinsam für **alle Panels** dieses Programmordners. In bisherigen Konfigurationen bleiben die Passwortfunktionen aus, bis du sie aktivierst.

| Gewünschtes Verhalten | `persistSession` | `passwordManager` | `autoFillPasswords` |
| --- | --- | --- | --- |
| Temporäres Profil | `false` | `false` | `false` |
| Nur Sitzung behalten | `true` | `false` | `false` |
| Speichern anbieten, Zugang selbst auswählen | `true` | `true` | `false` |
| Speichern anbieten und automatisch ausfüllen | `true` | `true` | `true` |

Firefox ordnet gespeicherte Anmeldungen der jeweiligen Website zu. Das automatische Ausfüllen schickt das Formular nicht selbst ab. Bei fremden Anmeldeanbietern, mehreren Konten oder besonderen Formularen kann eine manuelle Auswahl nötig sein. Verwende die Speicherung nur auf einem vertrauenswürdigen Windows-Konto.

Das Ausschalten der Optionen lässt gespeicherte Einträge bestehen. Zum vollständigen Abmelden melde dich bei der Website ab und lösche bei Bedarf den gespeicherten Zugang in der Passwortverwaltung. Eine laufende Sitzung kann auch nach dem Löschen des Passworts gültig bleiben.

## Aktualisieren und über SimulatorSeatControl fokussieren

Beende die alte Version und ersetze nur `PanelPilot.exe` im bisherigen Ordner. Behalte deine eigene `panels.json`. Seit Version 0.2.0 ist die obere Leiste ein eigenes Windows-Hauptfenster mit PanelPilot-Symbol. Die Verknüpfung in SimulatorSeatControl muss auf **PanelPilot.exe** zeigen. Falls du dort eine abweichende EXE für die Statuserkennung ausgewählt hast, ordne ebenfalls **PanelPilot.exe** zu.

Mit **Fokus** holst du die Leiste samt zugehörigem Firefox-Fenster zurück. Das aktive Panel und die übrigen Tabs bleiben erhalten. Während Firefox startet, kann kurz „kein Fenster“ erscheinen. Sobald die Leiste sichtbar ist, kann SimulatorSeatControl sie bei der nächsten Statusabfrage erkennen.

## Borduhr mit Simulatorzeit

Die bisherige Konfiguration `{ "name": "Borduhr", "url": "demo:clock" }` bleibt gültig. Links stehen die reale UTC und die Ortszeit des Rechners. Rechts siehst du die UTC des Simulators und die Ortszeit am Flugzeug. Die Stoppuhr misst die reale Laufzeit.

Für die rechte Seite liest PanelPilot über [SimConnect](https://docs.flightsimulator.com/html/Programming_Tools/SimConnect/SimConnect_SDK.htm) die Werte [ZULU TIME und LOCAL TIME](https://docs.flightsimulator.com/html/Programming_Tools/Environment_Variables.htm) aus MSFS 2020. Du kannst im Simulator eine andere Tageszeit wählen. Die Borduhr übernimmt neue Werte direkt, ohne die Uhr des PCs zu ändern.

1. Wenn du bereits die native x64-Datei `SimConnect.dll` aus deinem MSFS-2020-SDK für CockpitPilot verwendest, kopiere diese neben `PanelPilot.exe`. Die verwaltete Datei `Microsoft.FlightSimulator.SimConnect.dll` ist dafür ungeeignet.
2. Ist das SDK auf demselben PC installiert, sucht PanelPilot auch unter `%MSFS_SDK%\SimConnect SDK\lib\SimConnect.dll` und `C:\MSFS SDK\SimConnect SDK\lib\SimConnect.dll`. Bei einem Treffer entfällt das Kopieren. Das ZIP enthält keine SimConnect-Bibliothek.
3. Öffne in MSFS einen Flug und wechsle zur **Borduhr**. Die Anzeige **Verbunden** bestätigt den Empfang von Zeitdaten. Zur Kontrolle kannst du im Simulator die Tageszeit verstellen. Die linke UTC muss weiter der realen Uhr folgen.

PanelPilot benötigt dafür weder einen laufenden CockpitPilot noch SimBridge. Nur bei konfigurierter Borduhr wird eine Verbindung versucht. Fehlt die Bibliothek, erscheint ein Hinweis. Ohne aktuelle Daten bleiben beide Simulatorfelder auf `--:--:--`. Nach sechs Sekunden ohne Messwert verwirft PanelPilot die letzte Anzeige und versucht nach fünf Sekunden erneut, eine Verbindung herzustellen. Normale Webpanels und die Stoppuhr funktionieren unabhängig davon.

## Deine Seiten einrichten

Schließe PanelPilot und öffne `panels.json` neben der EXE mit dem Editor. Speichere die Datei als UTF-8 und starte PanelPilot erneut. So kannst du die [Remote MCDU von FlyByWire](https://docs.flybywiresim.com/tools/simbridge/simbridge-feature-guides/remote-displays/remote-mcdu/) mit einem Notizblock kombinieren. Dazu muss SimBridge laufen.

```json
{
  "panels": [
    {
      "name": "MCDU",
      "url": "http://simbridge.local:8380/interfaces/mcdu",
      "allow": ["http://simbridge.local:8380/interfaces/mcdu/"]
    },
    { "name": "Borduhr", "url": "demo:clock" },
    { "name": "Notizen", "url": "demo:notes" }
  ]
}
```

| Einstellung | Bedeutung |
| --- | --- |
| `panels` | Mindestens ein Panel. Alle starten zusammen. Der erste Eintrag ist zuerst sichtbar. |
| `name` | Eindeutige Beschriftung der Schaltfläche. Die Reihenfolge folgt der Liste. |
| `url` | Vollständige HTTP- oder HTTPS-Adresse ohne Benutzername und Passwort. Die beiden lokalen Beispiele heißen `demo:clock` und `demo:notes`. |
| `mode` | Je Panel wählst du `strict`, `domain` oder `free`. Ohne Angabe gilt `strict`. Die lokalen Beispiele verwenden immer `strict`. |
| `allow` | Optionale zusätzliche exakte Zieladressen für genau dieses Panel, etwa für eine Weiterleitung. Keine Platzhalter. |
| `domains` | Optionale Liste weiterer erlaubter Server im Modus `domain`. Gib das Protokoll und bei Bedarf den Port an. |
| `persistSession` | Auf derselben Ebene wie `panels`. Mit `true` behält Firefox das eigene PanelPilot-Profil nach dem Beenden. Standard ist `false`. |
| `passwordManager` | Aktiviert die Speicherabfrage von Firefox. Erfordert `persistSession` und ist standardmäßig aus. |
| `autoFillPasswords` | Erlaubt Firefox, passende Anmeldefelder automatisch auszufüllen. Erfordert `passwordManager` und ist standardmäßig aus. |
| `monitor` | Optionale Zahl auf derselben Ebene wie `panels`. `"monitor": 2` verwendet den zweiten Bildschirm in der Reihenfolge von Windows Forms. Diese kann von den Nummern der Windows-Anzeigeeinstellungen abweichen. Ohne Angabe bleibt Firefox auf seinem Startbildschirm. |

Wenn die Namen nicht mehr in die Leiste passen, blätterst du mit den Pfeilen. Die Zahl links im Panel zeigt dessen Position an. **…** bedeutet, dass es lädt, **×** markiert ein gesperrtes Ziel und **!** einen Ladefehler. Prüfe bei Problemen die Adresse, den Port und ob der Dienst läuft. Danach kannst du es mit **↻** erneut versuchen.

## Navigation und Anmeldung

PanelPilot prüft HTTP(S)-Ziele im Hauptfenster jedes Panels und in zugehörigen Anmeldefenstern vor der Anfrage. Die Regeln gelten auch für Weiterleitungen.

| Modus | Erlaubte Ziele |
| --- | --- |
| `strict` | Nur die Startadresse und einzelne Adressen aus `allow`. Protokoll, Host, Port, Pfad und Abfrage müssen passen. Der Teil ab `#` darf sich ändern. |
| `domain` | Alle Pfade und Abfragen auf dem Server der Startadresse und auf den unter `domains` genannten Servern. Einzelne Ziele aus `allow` bleiben gültig. |
| `free` | Alle HTTP- und HTTPS-Ziele ohne eingebettete Anmeldedaten. Es gibt weiterhin keine Adressleiste. |

Bei `domain` müssen Protokoll und Port übereinstimmen. `https://*.navigraph.com` erlaubt etwa `identity.api.navigraph.com`. Die Hauptdomain `https://navigraph.com` braucht einen eigenen Eintrag. Verwende unter `domains` keine Pfade oder Abfragen.

Bei `domain` und `free` zeigt die aktive Schaltfläche den aktuellen Server an. Normale Links und Formulare mit neuem Tab öffnen sich im Panel. Für ein per Skript geöffnetes Anmeldefenster ist ein zusätzlicher Tab desselben Panels möglich. Mit **←** anstelle von **↻** schließt du ihn und kehrst zum Panel zurück. Im Modus `strict` schließt PanelPilot zusätzliche Tabs weiterhin.

## Wo liegen meine Daten?

Firefox läuft mit Gecko im [Kioskmodus](https://support.mozilla.org/de/kb/firefox-unternehmens-kiosk-modus). Dein normales Firefox-Profil, seine Erweiterungen und deine vorhandenen Tabs bleiben getrennt. PanelPilot übernimmt keine Anmeldungen aus deinem normalen Firefox. Firefox verwaltet gespeicherte Zugangsdaten im eigenen Profil. In der Konfiguration und den Sicherungen stehen nur die Schalter für diese Funktionen.

- Ohne `persistSession` oder mit `false` verwendet PanelPilot ein temporäres Profil und entfernt es beim normalen Beenden.
- Mit `true` teilen sich alle Panels ein eigenes Firefox-Profil pro Windows-Benutzer und Programmordner unter `%LOCALAPPDATA%\PanelPilot\Profiles`. Dort können dauerhafte Cookies, Website-Speicher, Cache und Verlauf erhalten bleiben. Beim Verschieben der EXE in einen neuen Ordner entsteht ein separates Profil.
- Abmelden kannst du dich auf der jeweiligen Website. Setzt du alle drei Schalter zurück auf `false`, bleibt das gespeicherte Profil ungenutzt auf der Festplatte. Ein erneutes Aktivieren kann die vorherige Sitzung wieder verfügbar machen.

## Grenzen des Kioskmodus

- Downloads sind deaktiviert. Eingebettete Inhalte, Skripte, Datenanfragen und WebSockets dürfen für die Funktion der Panels weitere Server erreichen. Eine Web-App kann ihre Ansicht innerhalb desselben Dokuments ändern.
- Für vertrauenswürdige Panels auf deinem eigenen Rechner gedacht. Tastenkombinationen des Betriebssystems bleiben verfügbar. PanelPilot nutzt [WebDriver BiDi](https://developer.mozilla.org/de/docs/Web/WebDriver/How_to/Create_BiDi_connection) über einen zufälligen lokalen Port. Andere Prozesse auf demselben Rechner können versuchen, darauf zuzugreifen. Für öffentlich zugängliche Terminals sind zusätzliche Windows-Richtlinien erforderlich.

Lege keine Passwörter oder Zugriffstoken in den Adressen ab. Deine persönliche `panels.json` und ihre Sicherungen sind in Git ausgeschlossen.

## Selbst bauen und testen

Für den Build brauchst du das [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) auf Windows x64. Öffne im Repository eine Eingabeaufforderung oder PowerShell und starte das Build-Skript.

```powershell
.\build.cmd
```

Das Skript prüft die Konfiguration und die URL-Regeln und erzeugt die eigenständig lauffähige EXE in `out\win-x64`. Eine dort vorhandene `panels.json` bleibt erhalten. Der zusätzliche Integrationstest öffnet ein sichtbares Firefox-Vollbildfenster und beendet es nach dem Test wieder.

```powershell
dotnet run --project tests -c Release -- --firefox
dotnet run --project tests -c Release -- --sessions
dotnet run --project tests -c Release -- --passwords
```

Die Tests verwenden nur lokale Testseiten. Sie prüfen Vollbild, Platz für die Leiste, Umschalten, Formulareingaben, Datenanfragen und gesperrte Navigationen. Der Sitzungstest simuliert einen Anmeldeanbieter, prüft Weiterleitungen, Pop-ups und die Rückkehr zum Panel sowie Cookies und Websitedaten nach dem Neustart. Der Passworttest verwendet ein isoliertes Testprofil mit erfundenen Formulardaten und prüft die Firefox-Speicherabfrage sowie das Ausfüllen nach einem Neustart. Ein echtes Navigraph-Konto wird dafür nicht verwendet.

Der Windows-Build auf GitHub prüft zusätzlich die Simulatorzeit mit einer nachgebildeten x64-Schnittstelle unter `tests/ClockFixture.c`. Sie liegt ausschließlich im temporären Verzeichnis des Testrechners. Ein weiterer Test startet die veröffentlichte EXE und prüft das Auffinden, Minimieren und Fokussieren über dieselben Windows-Funktionen wie SimulatorSeatControl. Ein Test im laufenden Simulator bleibt separat erforderlich.
