# PanelPilot

[![Windows x64](https://github.com/SebLeitner/PanelPilot/actions/workflows/windows.yml/badge.svg)](https://github.com/SebLeitner/PanelPilot/actions/workflows/windows.yml)

PanelPilot öffnet deine Webpanels in Firefox im Vollbild. Oben bleibt eine schmale Leiste mit den Namen aus deiner Konfiguration. Tippe auf einen Namen, um das Panel zu wechseln. Die übrigen Seiten bleiben geöffnet. Es gibt keine Adressleiste, Suche oder Schaltfläche für neue Tabs.

## In einer Minute ausprobieren

1. Installiere die aktuelle [Desktopversion von Mozilla Firefox](https://www.mozilla.org/de/firefox/new/) unter Windows 10 oder 11 (x64).
2. Öffne [Windows x64 in GitHub Actions](https://github.com/SebLeitner/PanelPilot/actions/workflows/windows.yml). Wähle den letzten erfolgreichen Lauf auf `main` und lade unter **Artifacts** das Paket **PanelPilot-win-x64** herunter. Melde dich dafür bei GitHub an.
3. Entpacke die ZIP vollständig und starte `PanelPilot.exe`. Die .NET-Laufzeit ist enthalten. Die EXE ist nicht digital signiert.
4. Starte die Stoppuhr in der Borduhr. Wechsle zum Notizblock, tippe etwas ein und wechsle zurück. Beide Beispielseiten laufen lokal und benötigen keinen Simulator.

Mit **↻** öffnest du die konfigurierte Startadresse des gewählten Panels erneut. **×** rechts oben fragt vor dem Beenden nach. **Alt+F4** schließt das Fenster ebenfalls. Nicht gespeicherte Eingaben gehen beim Neuladen oder Beenden verloren.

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
    { "name": "Notizen", "url": "demo:notes" }
  ]
}
```

| Einstellung | Bedeutung |
| --- | --- |
| `panels` | Mindestens ein Panel. Alle starten zusammen. Der erste Eintrag ist zuerst sichtbar. |
| `name` | Eindeutige Beschriftung der Schaltfläche. Die Reihenfolge folgt der Liste. |
| `url` | Vollständige HTTP- oder HTTPS-Adresse ohne Benutzername und Passwort. Die beiden lokalen Beispiele heißen `demo:clock` und `demo:notes`. |
| `allow` | Optionale zusätzliche Zieladressen für genau dieses Panel, etwa für eine Weiterleitung. Keine Platzhalter. |
| `monitor` | Optionale Zahl auf derselben Ebene wie `panels`. `"monitor": 2` verwendet den zweiten Bildschirm in der Reihenfolge von Windows Forms. Diese kann von den Nummern der Windows-Anzeigeeinstellungen abweichen. Ohne Angabe bleibt Firefox auf seinem Startbildschirm. |

Wenn die Namen nicht mehr in die Leiste passen, blätterst du mit den Pfeilen. Die Zahl links im Panel zeigt dessen Position an. **…** bedeutet, dass es lädt, **×** markiert ein gesperrtes Ziel und **!** einen Ladefehler. Prüfe bei Problemen die Adresse, den Port und ob der Dienst läuft. Danach kannst du es mit **↻** erneut versuchen.

## Was wird eingeschränkt?

- Firefox läuft mit Gecko im [Kioskmodus](https://support.mozilla.org/de/kb/firefox-unternehmens-kiosk-modus) in einem temporären Profil. Das reguläre Firefox-Profil, seine Erweiterungen und deine vorhandenen Tabs bleiben getrennt. Beim normalen Beenden entfernt PanelPilot das temporäre Profil. Anmeldungen werden nicht zwischen Sitzungen übernommen.
- Für HTTP(S)-Navigationen im Hauptfenster jedes Panels prüft PanelPilot die Zieladresse vor der Anfrage. Protokoll, Host, Port, Pfad und Abfrage müssen zur Startadresse oder zu einem Eintrag in `allow` passen. Der Teil ab `#` darf sich ändern. Auch ein zusätzlicher abschließender Schrägstrich kann eine weitere Freigabe erfordern.
- Neue Fenster und zusätzliche Tabs werden geschlossen. Downloads sind deaktiviert. Eingebettete Inhalte, Skripte, Datenanfragen und WebSockets dürfen für die Funktion der Panels weitere Server erreichen. Eine Web-App kann ihre Ansicht innerhalb desselben Dokuments ändern.
- Für vertrauenswürdige Panels auf deinem eigenen Rechner gedacht. Tastenkombinationen des Betriebssystems bleiben verfügbar. PanelPilot nutzt [WebDriver BiDi](https://developer.mozilla.org/de/docs/Web/WebDriver/How_to/Create_BiDi_connection) über einen zufälligen lokalen Port. Andere Prozesse auf demselben Rechner können versuchen, darauf zuzugreifen. Für öffentlich zugängliche Terminals sind zusätzliche Windows-Richtlinien erforderlich.

Lege keine Passwörter oder Zugriffstoken in den Adressen ab. Deine persönliche `panels.json` ist in Git ausgeschlossen. Beim Aktualisieren die eigene Konfiguration sichern und nur die EXE ersetzen.

## Selbst bauen und testen

Für den Build brauchst du das [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) auf Windows x64. Öffne im Repository eine Eingabeaufforderung oder PowerShell und starte das Build-Skript.

```powershell
.\build.cmd
```

Das Skript prüft die Konfiguration und die URL-Regeln und erzeugt die eigenständig lauffähige EXE in `out\win-x64`. Eine dort vorhandene `panels.json` bleibt erhalten. Der zusätzliche Integrationstest öffnet ein sichtbares Firefox-Vollbildfenster und beendet es nach dem Test wieder.

```powershell
dotnet run --project tests -c Release -- --firefox
```

Der Test verwendet nur lokale Testseiten. Er prüft unter anderem Vollbild, den Platz für die Leiste, das Umschalten, erhaltene Formulareingaben, erlaubte Datenanfragen, gesperrte Navigationen, Weiterleitungen, Pop-ups und die Bereinigung des Profils.
