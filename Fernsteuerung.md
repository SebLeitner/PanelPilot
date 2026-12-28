# PanelPilot 0.5.0 · Fernsteuerung v1

## Update und Stream Deck

PanelPilot beenden. PanelPilot.exe, PanelPilotCtl.exe und Fernsteuerung.md aus dem Windows-Paket in den Programmordner kopieren. Eigene panels.json und SimConnect.dll behalten. Die EXE-Dateien aus Tasten in den bisherigen Tasten-Ordner kopieren. Bei identischen Pfaden bleiben die Belegungen unter System → Öffnen erhalten. Das alte Einrichten.cmd wird nicht mehr benötigt und würde die alten Starter wiederherstellen.

PanelPilot starten. In PowerShell im Programmordner testen.

~~~powershell
.\PanelPilotCtl.exe list
.\PanelPilotCtl.exe select 2
.\PanelPilotCtl.exe name "OVH PNL"
.\PanelPilotCtl.exe previous
.\PanelPilotCtl.exe next
.\PanelPilotCtl.exe status
~~~

Die acht Starter laufen ohne Konsole. Die ersten drei Zeichen des Dateinamens sind ein Sortierpräfix wie `01 `. Der Rest vor .exe ist der Panelname. Für eigene Tabs einen Starter kopieren und beispielsweise `09 SimBrief.exe` nennen. Maßgeblich ist der Name aus list, auch wenn der Tab außerhalb der sichtbaren Leiste liegt. Fehler stehen bei Schreibzugriff in Tasten/Tabwechsel.log.

Die Befehle verwenden dieselbe Firefox-Sitzung wie die Leiste. Ein offener Anmeldetab bleibt dem Panel zugeordnet. Ein Wechsel startet keinen Dienst und lädt keine Seite neu. Die Leiste wird weder angeklickt noch aktiviert. Holt Firefox den Fokus, versucht PanelPilot ihn dem vorherigen Fenster zurückzugeben. Windows kann das verhindern. Zuerst am Boden mit einem anderen aktiven Fenster testen.

## Vertrag für andere Anwendungen

Pro angemeldetem Windows-Benutzer und Sitzung eine laufende Instanz verwenden. Server und Client mit gleichen Rechten starten. Windows Named Pipe mit CurrentUserOnly, kein HTTP-Listener. Alle lokalen Programme desselben Benutzers mit passender Berechtigungsstufe können die Schnittstelle nutzen. Sie dürfen nur vorhandene Panels auswählen und Namen und Positionen lesen. Keine URLs, Skripte oder Zugangsdaten im Protokoll.

Pipe auf dem lokalen Computer: `\\.\pipe\PanelPilot.v1.<SID>.<SessionId>`. SID ist die Windows-Benutzer-SID, SessionId die dezimale Windows-Sitzungsnummer. Je Verbindung genau eine UTF-8-Zeile ohne BOM, höchstens 1024 Bytes vor LF, CRLF zulässig. Innerhalb von zwei Sekunden senden. Eine JSON-Zeile lesen, Verbindung schließen. Anfragen werden seriell bearbeitet. Bei fehlender Verbindung kurz warten. Nach Antwortverlust vor einem erneuten next oder previous zuerst status abfragen.

| Befehl | Wirkung |
|---|---|
| list | Alle Namen in Konfigurationsreihenfolge |
| status | Aktive Position und Name |
| select 2 | Position ab 1 |
| name OVH PNL | Vollständiger Name ohne Anführungszeichen auf der Pipe, Großschreibung egal |
| next | Nächstes Panel, nach dem letzten wieder zum ersten |
| previous | Vorheriges Panel, vor dem ersten zum letzten |

Beispielantworten

~~~json
{"ok":true,"active":1,"name":"Borduhr","panels":["Borduhr","Notizblock"]}
{"ok":true,"active":2,"name":"Notizblock","panels":null}
{"ok":false,"error":"invalid_index"}
~~~

active ist einsbasiert. panels ist nur bei list gefüllt. Erfolg bestätigt den Panelwechsel beziehungsweise die Abfrage. Er sagt nichts über den Ladezustand der Website oder den Windows-Fokus aus. Unbekannte Zusatzfelder ignorieren.

Fehlercodes sind invalid_index (Position außerhalb der Liste), unknown_name (Name fehlt), ambiguous_name (mehrere Treffer, select verwenden), unknown_command (Syntax), invalid_request (Kodierung oder Länge) und selection_failed (Firefox oder PanelPilot nicht bereit). Bei Zeitüberschreitung kann die Verbindung ohne Antwort schließen.

PanelPilotCtl schreibt die JSON-Antwort nach stdout. Exitcode 0 bedeutet Erfolg, 1 einen API-Fehler, 2 einen lokalen Fehler mit Beschreibung auf stderr. Die Hilfsprogramme verwenden das Windows .NET Framework 4.8. Verbindungsfrist 1,5 Sekunden, Antwortfrist 8 Sekunden.

### Direkter Aufruf aus PowerShell ohne Hilfsprogramm

~~~powershell
$sid = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
$session = (Get-Process -Id $PID).SessionId
$pipe = [IO.Pipes.NamedPipeClientStream]::new('.', "PanelPilot.v1.$sid.$session",
    [IO.Pipes.PipeDirection]::InOut, [IO.Pipes.PipeOptions]::Asynchronous,
    [Security.Principal.TokenImpersonationLevel]::Identification)
try {
    $pipe.Connect(1500)
    $bytes = [Text.Encoding]::UTF8.GetBytes("name Borduhr`n")
    $pipe.Write($bytes, 0, $bytes.Length)
    $reply = [IO.StreamReader]::new($pipe).ReadLineAsync()
    if (!$reply.Wait(8000)) { throw "Zeitüberschreitung" }
    $reply.Result | ConvertFrom-Json
} finally { $pipe.Dispose() }
~~~

### Python mit dem mitgelieferten Client

~~~python
import json, subprocess

def panel(*args):
    p = subprocess.run([r"C:\PanelPilot\PanelPilotCtl.exe", *args],
                       capture_output=True, timeout=12)
    if p.returncode == 2:
        raise RuntimeError(p.stderr.decode(errors="replace"))
    reply = json.loads(p.stdout)
    if not reply["ok"]:
        raise ValueError(reply["error"])
    return reply

print(panel("list"))
print(panel("name", "OVH PNL")["active"])
~~~
