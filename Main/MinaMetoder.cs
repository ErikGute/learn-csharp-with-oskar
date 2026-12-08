// =========================================================================
//  MinaMetoder.cs – en ANNAN FIL i samma projekt som Program.cs
// =========================================================================
//
//  Ett program delas ofta upp i flera filer. Program.cs är där programmet
//  börjar, och metoderna kan ligga i andra filer, som den här.
//
//  Klassen är static, så du anropar metoderna med klassens namn:
//      MinaMetoder.Rubrik("Hej")
//
//  Lägg gärna till egna metoder här och anropa dem från Program.cs.
// =========================================================================

/// <summary>Egna hjälpmetoder som Program.cs anropar.</summary>
public static class MinaMetoder
{
    /// <summary>
    /// Gör en rubrik av en text.
    /// Exempel:  Rubrik("Hej")  ->  "--- Hej ---"
    /// </summary>
    public static string Rubrik(string text)
    {
        return $"--- {text} ---";
    }

    // Prova: skriv en egen metod här, till exempel
    //     public static int Tredubbla(int tal)
    // som ger tal * 3. Anropa den sedan från Program.cs:
    //     Console.WriteLine(MinaMetoder.Tredubbla(5));
}
