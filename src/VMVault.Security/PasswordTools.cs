using System.Security.Cryptography;

namespace VMVault.Security;

public sealed record PasswordGeneratorOptions(
    int Length = 20, bool Upper = true, bool Lower = true, bool Digits = true, bool Symbols = true, bool AvoidAmbiguous = true);

public static class PasswordGenerator
{
    const string UpperSet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ", LowerSet = "abcdefghijklmnopqrstuvwxyz", DigitSet = "0123456789",
                 SymbolSet = "!#$%&*+-.:;=?@^_~", Ambiguous = "Il1O0o";

    /// <summary>CSPRNG-based; guarantees at least one char of each enabled class.</summary>
    public static char[] Generate(PasswordGeneratorOptions o)
    {
        var sets = new List<string>();
        if (o.Upper) sets.Add(UpperSet);
        if (o.Lower) sets.Add(LowerSet);
        if (o.Digits) sets.Add(DigitSet);
        if (o.Symbols) sets.Add(SymbolSet);
        if (sets.Count == 0) throw new ArgumentException("Selecciona al menos un tipo de carácter.");
        if (o.AvoidAmbiguous) sets = sets.Select(s => new string(s.Where(c => !Ambiguous.Contains(c)).ToArray())).ToList();
        int length = Math.Clamp(o.Length, Math.Max(8, sets.Count), 128);
        var all = string.Concat(sets);
        var result = new char[length];
        for (int i = 0; i < sets.Count; i++) result[i] = sets[i][RandomNumberGenerator.GetInt32(sets[i].Length)];
        for (int i = sets.Count; i < length; i++) result[i] = all[RandomNumberGenerator.GetInt32(all.Length)];
        // Fisher-Yates so the guaranteed chars are not always first
        for (int i = length - 1; i > 0; i--)
        {
            int j = RandomNumberGenerator.GetInt32(i + 1);
            (result[i], result[j]) = (result[j], result[i]);
        }
        return result;
    }
}

public enum StrengthLevel { VeryWeak, Weak, Fair, Strong, VeryStrong }

public static class PasswordStrength
{
    static readonly string[] Common =
    {
        "password", "passw0rd", "123456", "qwerty", "admin", "root", "toor", "letmein", "welcome", "changeme",
        "vagrant", "kali", "P@ssw0rd", "Password1", "abc123", "iloveyou", "monkey", "dragon", "administrator", "user"
    };

    /// <summary>Rough entropy estimate (charset size × length) with penalties for common words and repetition. Local only.</summary>
    public static (StrengthLevel Level, double Bits) Evaluate(ReadOnlySpan<char> pw)
    {
        if (pw.Length == 0) return (StrengthLevel.VeryWeak, 0);
        int pool = 0;
        bool lo = false, up = false, di = false, sy = false;
        var distinct = new HashSet<char>();
        foreach (var c in pw)
        {
            distinct.Add(c);
            if (char.IsLower(c)) lo = true; else if (char.IsUpper(c)) up = true; else if (char.IsDigit(c)) di = true; else sy = true;
        }
        if (lo) pool += 26; if (up) pool += 26; if (di) pool += 10; if (sy) pool += 33;
        double bits = Math.Min(pw.Length, distinct.Count * 2) * Math.Log2(pool);
        if (pw.Length < 10) bits = Math.Min(bits, 35); // short passwords fall to offline attacks regardless of charset
        var s = pw.ToString();
        foreach (var w in Common)
            if (s.Contains(w, StringComparison.OrdinalIgnoreCase)) { bits = Math.Min(bits, 20); break; }
        var level = bits switch { < 28 => StrengthLevel.VeryWeak, < 40 => StrengthLevel.Weak, < 60 => StrengthLevel.Fair, < 90 => StrengthLevel.Strong, _ => StrengthLevel.VeryStrong };
        return (level, bits);
    }
}
