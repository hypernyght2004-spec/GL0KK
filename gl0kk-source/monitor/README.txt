Foxhound Monitor
================

Läuft neben dem Spiel und zeigt, was ein Frame kostet:

- FPS und Frame-Zeiten (aus den Sekundenzeilen der Layer im Log; Median, p99, Frames über 50 und 100 ms).
  Steht Foxhounds "Log" auf "Warnings only", kommen die FPS aus dem Fenstertitel des Spiels (dort schreibt
  die Layer sie jede Sekunde hin); Frame-Zeiten und Ruckler gibt es dann nicht
- welcher Thread von victory.exe bremst (100 % = ein voller Kern), GPU-Auslastung, VRAM, RAM, Festplatte
- wo die Zeit hingeht: Vorbereiten auf der CPU (Kopien, Texturen) gegen GPU-Zeit, und ob gerade die CPU
  oder die GPU der Engpass ist
- ein kleines Overlay über dem Spiel (nimmt keine Klicks und keinen Fokus, abschaltbar, Ecke wählbar)
- ob der PC beim Spielen genug Speicher hat: freier RAM, Auslagerung (was Windows von der Platte zurückholt),
  und welche anderen Programme wie viel Speicher, Grafikspeicher und CPU belegen (im Bericht nur ihre Namen).
  Wird der Speicher knapp, steht das während des Spiels rot im Monitor, mit den größten anderen Programmen

Jede Sitzung wird aufgezeichnet (eine CSV-Zeile pro Sekunde) und endet mit einem Bericht ohne Pfade,
Benutzer- und PC-Namen. Stürzt das Spiel ab, steht im Bericht, wie: Exit-Code, die Absturzzeilen der Layer,
ihre crashes.log und die Einträge der Windows-Ereignisanzeige (Anwendungsfehler, Treiber-Resets).
Strg+Alt+M setzt während des Spiels eine Markierung („hier ruckelt es“), die im Bericht steht.

Benutzen
--------
1. Doppelklick auf "Foxhound Monitor.exe" (sie kann liegen, wo sie will).
2. SPIELEN drücken. Beim ersten Mal fragt der Monitor einmal, wo Foxhound.exe liegt, und merkt es sich
   (liegt er neben Foxhound.exe, findet er sie selbst). Er startet dann "Foxhound.exe --play": das Spiel
   mit deinen gespeicherten Einstellungen. Einstellungen ändern: "Foxhound-Einstellungen ...".
3. Mit dem Haken "Beim Öffnen gleich spielen" reicht danach ein Doppelklick auf den Monitor.
4. Nach dem Spielen: "Bericht ansehen ..." - kopieren oder die Datei an die Nachricht hängen.
   Steht "Log" in Foxhound auf "Warnings only", fragt SPIELEN einmal, ob es auf "Full" soll (nur diese
   eine Einstellung ändert sich; "Nein" fragt nicht wieder).
   Wird das Spiel anders gestartet (Foxhound.exe direkt), misst ein offener Monitor trotzdem mit.

Spielstände
-----------
Foxhound hat 4 Profile, jedes mit eigenen Saves (Spielstand 1 = der Ordner, den alle früheren Versionen
benutzt haben). Der Monitor zeigt sie als Karten unter SPIELEN: wie lange gespielt, wie oft gestartet,
Abstürze, Ø FPS und wann zuletzt. Die Zahlen kommen aus verlauf.csv (eine Zeile pro Sitzung); beim
ersten Start werden die Berichte, die schon da sind, eingelesen.

- Karte anklicken: dieser Spielstand wird beim nächsten SPIELEN geladen (Foxhounds "Profile").
- "Neuer Spielstand ...": startet das Spiel mit einem leeren Spielstand. Ist keiner frei, wird nach
  Rückfrage der gewählte ins Archiv VERSCHOBEN (nicht gelöscht):
  %LOCALAPPDATA%\victory\archiv\data-profileN-<Datum> (bei Spielstand 1: data-<Datum>).
  Zurückholen: Foxhound schließen, den jetzigen Ordner (z. B. %LOCALAPPDATA%\victory\data-profile4)
  wegschieben und den Archiv-Ordner unter seinem alten Namen zurücklegen.
- Beides geht nur, wenn Foxhound geschlossen ist (Foxhound hält seine Einstellungen im Speicher und würde
  die Auswahl sonst überschreiben).

Grafik-Check
------------
Eine Zeile unter dem Engpass und ein Abschnitt im Bericht zeigen, was im Bild fehlt und warum Texturen
spät kommen:
- Weggelassene Shader (VICTORY_LEAVE_OUT) mit dem Effekt, soweit bekannt, und wann das Spiel ihn zuerst
  brauchte.
- Die Treiber-Absturzliste: Pipelines, an denen der Grafiktreiber abstürzt (crashed-pipelines.txt und
  warm-bad.txt im Cache-Ordner). Foxhound lässt sie weg, statt abzustürzen; der Bericht nennt die, die
  das Spiel in der Runde gebraucht hat.
- Reparierte Shader: die Foxhound anders übersetzt (shader-variants.txt im Cache-Ordner), weil der
  Grafiktreiber an der normalen Form abstürzt. Diese Effekte laufen; das Vorbereiten findet solche
  Shader selbst und trägt sie ein.
- Draws und Dispatches ohne Pipeline pro Bild (fehlende Objekte oder Effekte), getrennt vom Raytracing,
  das Foxhound absichtlich auslässt.
- Wie viel Grafikspeicher Windows dem Spiel gibt (andere Programme wie Discord oder der Desktop belegen
  den Rest) und wie oft kein Platz für neue Texturen war (Spalte "Tex" im Verlauf: "voll").
- Ob Foxhound das Vorladen von Texturen bremst, weil weniger als 3 GB RAM frei sind (dann kommen
  Texturen erst, wenn man nah dran ist).
- Wie lange Lese-Aufträge des Streamings auf einen freien Helfer warten (ab der Layer vom 01.12.2026).

Was gelesen wird: die Logs des Launchers (%LOCALAPPDATA%\foxhound\logs), die crashes.log der Layer
(%LOCALAPPDATA%\victory\data*\<Titel>\crashes.log), ob ein Profil Saves hat (ob in ...\<Titel>\storage
Dateien liegen, nicht was drinsteht), der Fenstertitel des Spiels, Foxhounds launcher.ini, Prozess- und
Leistungszähler von Windows (auch die der anderen Programme: Name, Speicher, CPU) und die
Windows-Ereignisanzeige. Nicht gelesen wird der Ordner des Spiels.
Nichts geht ins Internet.
Was geschrieben wird: %LOCALAPPDATA%\foxhound\monitor\ (sitzung-*.csv, bericht-*.txt, verlauf.csv,
monitor.ini); in Foxhounds launcher.ini nur "profile" (Karte, "Neuer Spielstand") und "log" (nach Rückfrage).

Bauen
-----
scripts\build-monitor.ps1 baut target\monitor\Foxhound Monitor.exe mit dem C#-Compiler, der bei Windows
dabei ist (.NET Framework 4.8); es muss nichts installiert werden.

Für Entwickler: --logs <Ordner>, --out <Ordner>, --data <Ordner statt %LOCALAPPDATA%\victory>,
--launcher-ini <Datei>, --process <Name>, --selftest <Log> <Bericht> (wertet ein Log ohne Fenster aus),
--screenshot <png> --after <Sekunden,...> (speichert die Fenster als Bild).
