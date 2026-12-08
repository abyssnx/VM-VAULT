using System.Text;

namespace VMVault.Infrastructure;

public sealed record CsvCredentialRow(string Machine, string? Ip, string Title, string Username, char[] Password, string? Domain, string? Url, string? Notes);

/// <summary>
/// RFC 4180 CSV reader for credential imports. Recognised headers (case-insensitive, ES/EN):
/// maquina|machine|vm, ip, titulo|title|name, usuario|username|user, contraseña|password, dominio|domain, url, notas|notes.
/// The source file contains plaintext passwords: the UI warns the user to delete it securely.
/// </summary>
public static class CsvImport
{
    static readonly Dictionary<string, string> Aliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["maquina"] = "machine", ["máquina"] = "machine", ["machine"] = "machine", ["vm"] = "machine", ["host"] = "machine",
        ["ip"] = "ip", ["titulo"] = "title", ["título"] = "title", ["title"] = "title", ["name"] = "title", ["nombre"] = "title",
        ["usuario"] = "user", ["username"] = "user", ["user"] = "user", ["login"] = "user",
        ["contraseña"] = "password", ["contrasena"] = "password", ["password"] = "password", ["pass"] = "password",
        ["dominio"] = "domain", ["domain"] = "domain", ["url"] = "url", ["notas"] = "notes", ["notes"] = "notes",
    };

    public static List<CsvCredentialRow> Parse(TextReader reader)
    {
        var rows = ReadRecords(reader).ToList();
        if (rows.Count == 0) return new();
        var header = rows[0].Select(h => Aliases.TryGetValue(h.Trim(), out var k) ? k : "").ToArray();
        if (!header.Contains("user") && !header.Contains("password"))
            throw new FormatException("El CSV debe tener cabecera con al menos las columnas 'usuario' o 'contraseña'.");

        var result = new List<CsvCredentialRow>();
        foreach (var r in rows.Skip(1))
        {
            string? Col(string k) { int i = Array.IndexOf(header, k); return i >= 0 && i < r.Count && r[i].Length > 0 ? r[i] : null; }
            if (r.All(string.IsNullOrWhiteSpace)) continue;
            var machine = Col("machine") ?? Col("ip") ?? "Importadas";
            result.Add(new CsvCredentialRow(machine, Col("ip"), Col("title") ?? Col("user") ?? "Credencial", Col("user") ?? "",
                (Col("password") ?? "").ToCharArray(), Col("domain"), Col("url"), Col("notes")));
        }
        return result;
    }

    static IEnumerable<List<string>> ReadRecords(TextReader reader)
    {
        var field = new StringBuilder();
        var record = new List<string>();
        bool quoted = false, any = false;
        int c;
        while ((c = reader.Read()) != -1)
        {
            any = true;
            char ch = (char)c;
            if (quoted)
            {
                if (ch == '"') { if (reader.Peek() == '"') { reader.Read(); field.Append('"'); } else quoted = false; }
                else field.Append(ch);
                continue;
            }
            switch (ch)
            {
                case '"' when field.Length == 0: quoted = true; break;
                case ',' or ';': record.Add(field.ToString()); field.Clear(); break;
                case '\r': break;
                case '\n': record.Add(field.ToString()); field.Clear(); yield return record; record = new(); any = false; break;
                default: field.Append(ch); break;
            }
        }
        if (any) { record.Add(field.ToString()); yield return record; }
    }
}
