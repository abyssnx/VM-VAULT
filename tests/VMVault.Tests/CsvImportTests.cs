using VMVault.Infrastructure;

namespace VMVault.Tests;

public class CsvImportTests
{
    [Fact]
    public void Parses_quotes_separators_and_aliases()
    {
        var csv = "Máquina;IP;Usuario;Contraseña;Dominio;Notas\r\nDC01;10.0.0.10;Administrator;\"p;a\"\"ss\";LAB;\"línea1\nlínea2\"\r\n;;;;;\r\nweb;;admin;x;;\n";
        var rows = CsvImport.Parse(new StringReader(csv));
        Assert.Equal(2, rows.Count);
        Assert.Equal("p;a\"ss", new string(rows[0].Password));
        Assert.Equal(("DC01", "10.0.0.10", "LAB"), (rows[0].Machine, rows[0].Ip, rows[0].Domain));
        Assert.Equal("línea1\nlínea2", rows[0].Notes);
        Assert.Equal("admin", rows[1].Title);
    }

    [Fact]
    public void Rejects_file_without_credential_columns()
        => Assert.Throws<FormatException>(() => CsvImport.Parse(new StringReader("a,b\n1,2\n")));
}
