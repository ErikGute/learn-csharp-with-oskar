# Tester och autorättning

## Vad är ett test?

Ett test är en liten bit kod som **anropar din kod och kontrollerar
svaret**. Programmerare skriver tester för att snabbt kunna se att koden
fungerar, även efter att de har ändrat något.

Så här ser ett av testerna i övning 01 ut:

```csharp
[Fact(DisplayName = "01 · Uppgift 1: StorstAvTva – andra talet störst")]
public void AndraStorst()
{
    Assert.Equal(8, Ovningar.StorstAvTva(3, 8));
}
```

| Del | Betyder |
|---|---|
| `[Fact(...)]` | "Det här är ett test." `DisplayName` är namnet du ser i Test Explorer |
| `Ovningar.StorstAvTva(3, 8)` | Testet anropar **din** metod med 3 och 8 |
| `Assert.Equal(8, ...)` | Kontrollerar att svaret blev **8**. Annars blir testet rött |

Testerna ligger i projekten som slutar på `.Tests`. Du får gärna läsa dem.
Det är ett bra sätt att förstå exakt vad som krävs. Men **ändra inte i
dem**.

---

## Grönt, rött och blått

| Symbol | Betyder |
|---|---|
| ✅ Grön bock | Testet gick igenom. Din kod gav rätt svar |
| ❌ Rött kryss | Testet gick inte igenom. Fel svar, eller så kraschade koden |
| ⓘ Blå/grå ikon | Testet har inte körts än |

Från början är nästan alla tester röda, eftersom metoderna bara innehåller
`throw new NotImplementedException();`. Det är meningen. Ditt jobb är att
göra dem gröna, en i taget.

---

## Två ställen där testerna körs

| | På din dator | På GitHub (autorättning) |
|---|---|---|
| **Var** | Test Explorer i Visual Studio | Fliken **Actions** i din fork |
| **När** | När du högerklickar på övningens `Tests`-projekt → **Run Tests** (och i Kursappen varje gång du sparar) | Automatiskt, varje gång du pushar |
| **Till för** | Dig, medan du jobbar | Dig *och* läraren. Det är den som räknas |
| **Kräver** | .NET på datorn | Ingenting, det körs på GitHubs servrar |

Det är **samma tester** på båda ställena. Är de gröna hos dig blir de
nästan alltid gröna på GitHub också.

---

## Vad händer när du pushar?

```
  Du kör git push
        │
        ▼
  GitHub tar emot dina commits
        │
        ▼
  GitHub Actions startar en tom dator på internet
        │
        ├── 1. Hämtar din kod
        ├── 2. Installerar .NET
        ├── 3. Bygger allt och kör alla tester
        ├── 4. Gör en tabell med resultatet
        ├── 5. Granskar kodstilen och ger tips
        └── 6. Skriver hur många tester som är gröna (läraren ser det)
        │
        ▼
  ✅ eller ❌ visas vid din commit
```

Instruktionerna för stegen ligger i filen
`.github/workflows/autorattning.yml`. Det tar ungefär en minut.

### Så ser du resultatet
1. Gå till **din fork** på GitHub.
2. Klicka på fliken **Actions**.
3. Klicka på den översta körningen.
4. Scrolla ner till **Resultat för autorättningen**. Där finns en tabell
   med alla tester, ✅ eller ❌, och en kommentar om vad som är fel.

Du ser också en liten ✓ eller ✗ bredvid din senaste commit på forkens
startsida. Klickar du på den ser du raden **progression**, t.ex.
`23/35 01:5/5 02:4/4 …`: hur många tester som är gröna, totalt och per
övning (`bygg` betyder att övningen inte går att kompilera).

### Vad läraren ser
Läraren ser **progression**-raden för din senaste push, alltså hur långt du
har kommit i varje övning, och när du senast pushade. Läraren behöver inte
ladda ner din kod för det. Därför är det bra att pusha ofta, även när allt
inte är klart.

### Om körningen är röd
Det betyder att **minst ett** test inte gick igenom. Det är helt normalt
så länge du inte är klar med alla övningar. Titta i tabellen för att se
**vilka** tester som är röda.

Står det *"Koden gick inte att kompilera"* finns det ett kompileringsfel
någonstans. Då kan inga tester köras alls. Bygg i Visual Studio och kolla
**Error List**.

---

## Kursappen: din dashboard (på din egen dator)

Du kan se hur långt du har kommit utan att pusha och utan internet.

**Installera den en gång:** dubbelklicka på **`installera.cmd`** i repomappen.
Då får du ikonen **Kursappen** i Start-menyn och på skrivbordet. Starta den
som vilket program som helst. (Vill du inte installera? Dubbelklicka på
**`dashboard.cmd`** i stället.)

Kursappen öppnar en sida i webbläsaren och ligger sedan och **vaktar din
kod**. Varje gång du sparar en fil bygger den om och kör testerna för just
den övningen, och sidan uppdateras av sig själv efter några sekunder. Du
behöver aldrig ladda om. På sidan finns:

- **Förloppsstaplar** för varje övning, och totalt
- **Nästa steg**: det första testet som inte är grönt än, med en förklaring
- **Byggfel**: om koden inte går att bygga syns det direkt på övningens kort
- **Utveckling**: en graf över hur många tester du har haft gröna
- **Kodtips**: samma tips som i GitHub Actions
- **Alla tester**, övning för övning
- **Uppslagsbok**: sök efter C#-ord, metoder, felmeddelanden, git- och dotnet-kommandon (tryck **/** för att söka)
- **Exit ticket**: när läraren startar ett quiz i slutet av lektionen dyker det upp här

Under **⚙ Inställningar** kan du skriva ditt namn, så att läraren ser vem du
är. I klassrummet hittar Kursappen lärarens dator av sig själv. Om den inte
gör det, skriv in adressen som läraren visar.

Resultaten sparas i mappen `min-dashboard`, som bara finns på din dator. Den
laddas inte upp till GitHub. Läraren ser bara hur många tester du har gröna
och dina quizsvar, aldrig din kod.

> **Läraren har uppdaterat Kursappen?** Då visas en lila rad längst ner på
> sidan. Stäng appen (stäng det minimerade fönstret) och dubbelklicka på
> `installera.cmd` igen. Avinstallera med `avinstallera.cmd`.

Uppslagsboken finns också som en egen fil: öppna **`uppslagsbok.html`** i
repomappen.

---

## Tips om kodstil

Samtidigt som testerna körs granskas din kod mot kursens
[kodstandard](kodstandard.md). Tipsen syns i sammanfattningen under
**💡 Tips om kodstil**, som små notiser i koden på GitHub, och i
Kursappen. **Tipsen påverkar aldrig rättningen.**

---

## Varför testar man på GitHub också?

- **Läraren ser samma resultat som du**, utan att behöva ladda ner din kod.
- **Det är rättvist.** Alla rättas på exakt samma sätt, på en ren dator.
- **Det är så det fungerar på riktigt.** De flesta företag kör tester
  automatiskt varje gång någon pushar kod. Det kallas *CI*, Continuous
  Integration.

---

## Kör programmet först, testerna sedan

| | ▶ Programmet (Provkör) | 🧪 Testerna |
|---|---|---|
| Vem väljer värdena? | Exemplen i README, och du under *Prova själv* | Läraren |
| Vad ser du? | *Ditt svar* bredvid vad det *ska bli* | Rätt eller fel |
| Bäst för | Att se vad koden gör och förstå den | Att kontrollera alla fall, även kantfallen |

Kör **programmet** efter varje uppgift. Kör **testerna** när programmet visar `RÄTT`.
Se [Testkör din kod själv](testkora.md).
