# Ahnentafel – Kurzanleitung

Windows-Anwendung zur Verwaltung eines Stammbaums (ein Benutzer, keine Anmeldung).

## Installieren und starten

1. Voraussetzung: **.NET 10 Desktop Runtime** (x64).
2. Den Ordner `publish\Ahnentafel` an einen beschreibbaren Ort kopieren, z. B.
   `D:\Ahnentafel` oder `Dokumente\Ahnentafel` – **nicht** nach `C:\Programme`.
3. `Ahnentafel.exe` starten.

Alle Daten liegen im Unterordner `Daten` neben der Anwendung. Die Titelleiste zeigt das Builddatum.

**Neue Version einspielen:** Anwendung beenden und nur `Ahnentafel.exe` ersetzen;
der Ordner `Daten` bleibt unverändert.

## Personen

- **Neue Person** anlegen, Stammdaten ausfüllen, **Speichern** (Strg+S).
  Mindestens Vorname oder Nachname ist nötig.
- Datumsangaben: `JJJJ`, `MM.JJJJ` oder `TT.MM.JJJJ`.
- Die Reiter *Familie*, *Krankheiten*, *Bilder* und *Unterlagen* sind nach dem ersten Speichern nutzbar.
- **Familie:** leibliche Eltern wählen, Ehen erfassen (auch mehrere, mit Ende und Grund),
  Kinder zuordnen. Fehlende Personen können im Auswahlfenster direkt angelegt werden.
- **Bilder / Unterlagen:** über *Hinzufügen* oder mit der Maus hineinziehen. Die Dateien werden
  kopiert, das Original bleibt erhalten. Unterlagen brauchen eine Bezeichnung; Tags durch Komma trennen.
  *Für weitere Personen* legt eine unabhängige Kopie an.
- **Porträt:** im Reiter *Bilder* ein Bild wählen und *Porträt setzen/aufheben*.

## Stammbaum

Ausgangsperson, Richtung und Anzahl der Ebenen wählen; die Ausgangsperson ist Ebene 1.

- **Nachfahren** oder **Vorfahren:** eine Richtung, von links nach rechts.
- **Beide:** Vorfahren links, Nachfahren rechts, die Ebenen getrennt wählbar. Geschwister und
  Halbgeschwister stehen über und unter der Ausgangsperson (ohne deren Partner und Kinder).
  Halbgeschwister sind nur mit dem gemeinsamen Elternteil verbunden.
- Weicht der Geburtsname vom Nachnamen ab, erscheint er überall in Klammern, z. B.
  `Noack (geb. Schmidt)`; im Stammbaum steht er in einer eigenen Zeile unter den Vornamen.
- Ein Kästchen zeigt Vornamen (Rufname fett), Geburtsname, Nachname sowie Datum und Ort von Geburt (`*`)
  und Tod (`†`). Bei langen Texten werden die Kästchen breiter.
- Verschieben mit gedrückter Maustaste, Zoomen mit Strg+Mausrad, Klick öffnet die Person.
- Ein dicker Rahmen kennzeichnet die Ausgangsperson, grau hinterlegt sind Ehepartner,
  gestrichelt sind mehrfach vorkommende Personen.
- *Drucken* und *PDF speichern*: auf eine Seite verkleinert oder auf mehrere Seiten zum Zusammenkleben.

## Auswertungen

- **Dokumentsuche:** nach Tags (alle gewählten müssen passen) und Bezeichnung, auf Wunsch auch Bilder.
- **Krankheiten:** Betroffene je Krankheit sowie die Krankheiten der Vorfahren einer Person.
- **Jahrestage:** Geburtstage lebender Personen und Hochzeitstage bestehender Ehen
  (nur Daten mit Tag und Monat).

## Sicherung

Im Reiter *Sicherung* eine ZIP-Datei erstellen – am besten regelmäßig und auf einem anderen
Datenträger. Beim Wiederherstellen wird der bisherige Ordner nicht gelöscht, sondern als
`Daten_vor_Wiederherstellung…` neben der Anwendung aufbewahrt.

Gelöschte Dateien landen im Windows-Papierkorb. Auf Laufwerken ohne Papierkorb
(USB-Stick, Netzlaufwerk) wird vorher ausdrücklich nachgefragt.

Die Daten sind nicht verschlüsselt. Wer Zugriff auf den Ordner hat, kann auch die
Gesundheitsangaben lesen.

## Entwickeln

```
dotnet build Ahnentafel.slnx
dotnet test tests\Ahnentafel.Core.Tests
dotnet publish src\Ahnentafel.App -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish\Ahnentafel
```

`PDFsharp` ist bewusst auf Version 6.2.4 (MIT-Lizenz) festgelegt; ab 6.5 gilt eine andere Lizenz.
