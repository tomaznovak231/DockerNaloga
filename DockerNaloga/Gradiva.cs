using Microsoft.AspNetCore.Http.Features;
using Microsoft.Data.Sqlite;

namespace DockerNaloga;

// UZ16 Nalaganje lastnih gradiv: uporabnik naloži datoteko, ki je shranjena v njegovem računu.
// Datoteke so shranjene v bazi (stolpec BLOB), zato ni mape in ni težav s pravicami ali z izgubo datotek ob deployu,
// ki ne bi veljale tudi za samo bazo.
public static class Gradiva
{
    public const long NajvecBajtov = 50L * 1024 * 1024; // 50 MB

    // Dovoljene vrste gradiv. Vse ostalo (npr. .exe) je zavrnjeno.
    private static readonly string[] DovoljeneKoncnice =
        { ".pdf", ".doc", ".docx", ".ppt", ".pptx", ".xls", ".xlsx", ".txt", ".odt" };

    private static SqliteConnection Odpri()
    {
        var c = new SqliteConnection(Uporabnik.Povezava);
        c.Open();
        return c;
    }

    public static void Inicializiraj()
    {
        using var c = Odpri();
        using var cmd = c.CreateCommand();
        cmd.CommandText = @"
            CREATE TABLE IF NOT EXISTS Gradivo (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                UporabnikId INTEGER NOT NULL,
                Ime TEXT NOT NULL,
                Velikost INTEGER NOT NULL,
                Vsebina BLOB NOT NULL,
                Datum TEXT NOT NULL DEFAULT (datetime('now')),
                FOREIGN KEY (UporabnikId) REFERENCES Uporabnik(Id) ON DELETE CASCADE
            );";
        cmd.ExecuteNonQuery();
    }

    // Kestrel privzeto sprejme telo zahtevka do približno 30 MB. Za nalaganje gradiv omejitev
    // za ta zahtevek dvignemo malo nad 50 MB, natančno velikost pa preveri Preveri().
    public static void DovoliVelikoTelo(HttpContext ctx)
    {
        var omejitev = ctx.Features.Get<IHttpMaxRequestBodySizeFeature>();
        if (omejitev != null && !omejitev.IsReadOnly)
            omejitev.MaxRequestBodySize = NajvecBajtov + 1024 * 1024;
    }

    // Vrne sporočilo napake ali null, če je datoteka v redu.
    public static string? Preveri(string? imeDatoteke, long velikost)
    {
        var ime = Path.GetFileName(imeDatoteke ?? "").Trim();
        if (ime.Length == 0) return "Ime datoteke manjka.";

        var koncnica = Path.GetExtension(ime).ToLowerInvariant();
        if (!DovoljeneKoncnice.Contains(koncnica))
            return $"Vrsta datoteke ni dovoljena. Dovoljene končnice: {string.Join(", ", DovoljeneKoncnice)}.";

        if (velikost <= 0) return "Datoteka je prazna.";
        if (velikost > NajvecBajtov) return "Datoteka je večja od 50 MB.";
        return null;
    }

    public static (bool uspeh, string sporocilo, int? gradivoId) Shrani(int uid, string? imeDatoteke, byte[] vsebina)
    {
        var napaka = Preveri(imeDatoteke, vsebina.Length);
        if (napaka != null) return (false, napaka, null);

        // Shranimo samo ime brez poti, da uporabnik ne more podtakniti poti do datoteke.
        var ime = Path.GetFileName(imeDatoteke!).Trim();

        using var c = Odpri();
        using var ins = new SqliteCommand(
            "INSERT INTO Gradivo (UporabnikId, Ime, Velikost, Vsebina) VALUES (@u, @ime, @velikost, @vsebina)", c);
        ins.Parameters.AddWithValue("@u", uid);
        ins.Parameters.AddWithValue("@ime", ime);
        ins.Parameters.AddWithValue("@velikost", vsebina.Length);
        ins.Parameters.AddWithValue("@vsebina", vsebina);
        ins.ExecuteNonQuery();

        using var idCmd = new SqliteCommand("SELECT last_insert_rowid();", c);
        return (true, "Gradivo shranjeno.", Convert.ToInt32(idCmd.ExecuteScalar()));
    }

    // Gradiva prijavljenega uporabnika, najnovejše prvo (vsebine datotek ne vrača).
    public static List<object> Pregled(int uid)
    {
        var seznam = new List<object>();
        using var c = Odpri();
        using var cmd = new SqliteCommand(
            "SELECT Id, Ime, Velikost, Datum FROM Gradivo WHERE UporabnikId=@u ORDER BY Datum DESC, Id DESC", c);
        cmd.Parameters.AddWithValue("@u", uid);
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            seznam.Add(new
            {
                Id = r.GetInt32(0),
                Ime = r.GetString(1),
                Velikost = r.GetInt64(2),
                Datum = r.GetString(3)
            });
        }
        return seznam;
    }

    // Vrne datoteko samo, če pripada uporabniku. Tuje ali neobstoječe gradivo vrne null.
    public static (string ime, byte[] vsebina)? Najdi(int uid, int gradivoId)
    {
        using var c = Odpri();
        using var cmd = new SqliteCommand("SELECT Ime, Vsebina FROM Gradivo WHERE Id=@id AND UporabnikId=@u", c);
        cmd.Parameters.AddWithValue("@id", gradivoId);
        cmd.Parameters.AddWithValue("@u", uid);
        using var r = cmd.ExecuteReader();
        if (!r.Read()) return null;
        return (r.GetString(0), r.GetFieldValue<byte[]>(1));
    }

    public static bool Izbrisi(int uid, int gradivoId)
    {
        using var c = Odpri();
        using var cmd = new SqliteCommand("DELETE FROM Gradivo WHERE Id=@id AND UporabnikId=@u", c);
        cmd.Parameters.AddWithValue("@id", gradivoId);
        cmd.Parameters.AddWithValue("@u", uid);
        return cmd.ExecuteNonQuery() > 0;
    }
}
