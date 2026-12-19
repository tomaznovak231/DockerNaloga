using Microsoft.Data.Sqlite;

namespace DockerNaloga;

// UZ17 Ocenjevanje knjig, UZ18 Komentiranje knjig, UZ19 Urejanje komentarjev (in brisanje komentarjev).
// Isti slog kot Kosarica: statične metode, povezava iz Uporabnik.Povezava.
public static class Ocene
{
    public const int NajvecZnakovKomentarja = 500;

    private static SqliteConnection Odpri()
    {
        var c = new SqliteConnection(Uporabnik.Povezava);
        c.Open();
        return c;
    }

    // Ustvari tabeli OcenaKnjige in KomentarKnjige, če še ne obstajata.
    // Kliče se enkrat ob zagonu (Program.cs) in v TestPriprava.cs.
    public static void Inicializiraj()
    {
        using var c = Odpri();
        using var cmd = c.CreateCommand();
        cmd.CommandText = @"
            CREATE TABLE IF NOT EXISTS OcenaKnjige (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                UporabnikId INTEGER NOT NULL,
                KnjigaId INTEGER NOT NULL,
                Vrednost INTEGER NOT NULL CHECK (Vrednost BETWEEN 1 AND 5),
                UNIQUE (UporabnikId, KnjigaId),
                FOREIGN KEY (UporabnikId) REFERENCES Uporabnik(Id) ON DELETE CASCADE,
                FOREIGN KEY (KnjigaId) REFERENCES Knjiga(Id) ON DELETE CASCADE
            );

            CREATE TABLE IF NOT EXISTS KomentarKnjige (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                UporabnikId INTEGER NOT NULL,
                KnjigaId INTEGER NOT NULL,
                Besedilo TEXT NOT NULL,
                Datum TEXT NOT NULL DEFAULT (datetime('now')),
                Urejeno TEXT,
                FOREIGN KEY (UporabnikId) REFERENCES Uporabnik(Id) ON DELETE CASCADE,
                FOREIGN KEY (KnjigaId) REFERENCES Knjiga(Id) ON DELETE CASCADE
            );";
        cmd.ExecuteNonQuery();
    }

    private static bool KnjigaObstaja(SqliteConnection c, int knjigaId)
    {
        using var cmd = new SqliteCommand("SELECT 1 FROM Knjiga WHERE Id=@k", c);
        cmd.Parameters.AddWithValue("@k", knjigaId);
        return cmd.ExecuteScalar() != null;
    }

    public static bool KnjigaObstaja(int knjigaId)
    {
        using var c = Odpri();
        return KnjigaObstaja(c, knjigaId);
    }

    // Prebere in preveri besedilo komentarja. Vrne sporočilo napake ali null, če je besedilo veljavno.
    private static string? PreveriBesedilo(string? besedilo, out string ocisceno)
    {
        ocisceno = (besedilo ?? "").Trim();
        if (ocisceno.Length == 0) return "Komentar ne sme biti prazen.";
        if (ocisceno.Length > NajvecZnakovKomentarja)
            return $"Komentar je predolg (največ {NajvecZnakovKomentarja} znakov).";
        return null;
    }

    private static int? LastnikKomentarja(SqliteConnection c, int komentarId)
    {
        using var cmd = new SqliteCommand("SELECT UporabnikId FROM KomentarKnjige WHERE Id=@id", c);
        cmd.Parameters.AddWithValue("@id", komentarId);
        var r = cmd.ExecuteScalar();
        return r == null ? null : Convert.ToInt32(r);
    }

    // ---------------------------------------------------------
    // UZ17: ocena 1 do 5. Ponovna ocena iste knjige posodobi staro (en uporabnik, ena ocena na knjigo).
    // ---------------------------------------------------------
    public static (bool uspeh, string sporocilo) Oceni(int uid, int knjigaId, int vrednost)
    {
        if (vrednost < 1 || vrednost > 5) return (false, "Ocena mora biti od 1 do 5.");

        using var c = Odpri();
        if (!KnjigaObstaja(c, knjigaId)) return (false, "Knjiga ne obstaja.");

        using var cmd = new SqliteCommand(
            @"INSERT INTO OcenaKnjige (UporabnikId, KnjigaId, Vrednost) VALUES (@u, @k, @v)
              ON CONFLICT (UporabnikId, KnjigaId) DO UPDATE SET Vrednost = excluded.Vrednost", c);
        cmd.Parameters.AddWithValue("@u", uid);
        cmd.Parameters.AddWithValue("@k", knjigaId);
        cmd.Parameters.AddWithValue("@v", vrednost);
        cmd.ExecuteNonQuery();

        return (true, "Ocena shranjena.");
    }

    // Povprečna ocena (na 2 decimalki) in število ocen. Brez ocen vrne (0, 0).
    public static (double povprecje, int stevilo) PovprecnaOcena(int knjigaId)
    {
        using var c = Odpri();
        using var cmd = new SqliteCommand(
            "SELECT COALESCE(AVG(Vrednost), 0.0), COUNT(*) FROM OcenaKnjige WHERE KnjigaId=@k", c);
        cmd.Parameters.AddWithValue("@k", knjigaId);
        using var r = cmd.ExecuteReader();
        r.Read();
        return (Math.Round(r.GetDouble(0), 2), r.GetInt32(1));
    }

    // ---------------------------------------------------------
    // UZ18: komentar dolžine 1 do 500 znakov (presledki na robovih se odrežejo).
    // ---------------------------------------------------------
    public static (bool uspeh, string sporocilo, int? komentarId) DodajKomentar(int uid, int knjigaId, string? besedilo)
    {
        var napaka = PreveriBesedilo(besedilo, out var ocisceno);
        if (napaka != null) return (false, napaka, null);

        using var c = Odpri();
        if (!KnjigaObstaja(c, knjigaId)) return (false, "Knjiga ne obstaja.", null);

        using var ins = new SqliteCommand(
            "INSERT INTO KomentarKnjige (UporabnikId, KnjigaId, Besedilo) VALUES (@u, @k, @b)", c);
        ins.Parameters.AddWithValue("@u", uid);
        ins.Parameters.AddWithValue("@k", knjigaId);
        ins.Parameters.AddWithValue("@b", ocisceno);
        ins.ExecuteNonQuery();

        using var idCmd = new SqliteCommand("SELECT last_insert_rowid();", c);
        var id = Convert.ToInt32(idCmd.ExecuteScalar());
        return (true, "Komentar dodan.", id);
    }

    // Komentarji knjige, najnovejši prvi. Če knjiga ne obstaja, vrne null.
    public static List<object>? PregledKomentarjev(int knjigaId)
    {
        using var c = Odpri();
        if (!KnjigaObstaja(c, knjigaId)) return null;

        var seznam = new List<object>();
        using var cmd = new SqliteCommand(
            @"SELECT k.Id, k.UporabnikId, u.Ime, u.Priimek, k.Besedilo, k.Datum, k.Urejeno
              FROM KomentarKnjige k
              JOIN Uporabnik u ON u.Id = k.UporabnikId
              WHERE k.KnjigaId=@k
              ORDER BY k.Datum DESC, k.Id DESC", c);
        cmd.Parameters.AddWithValue("@k", knjigaId);
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            seznam.Add(new
            {
                Id = r.GetInt32(0),
                UporabnikId = r.GetInt32(1),
                Avtor = r.GetString(2) + " " + r.GetString(3),
                Besedilo = r.GetString(4),
                Datum = r.GetString(5),
                Urejeno = r.IsDBNull(6) ? null : r.GetString(6)
            });
        }
        return seznam;
    }

    // ---------------------------------------------------------
    // UZ19: urejanje lastnega komentarja. Vrne HTTP kodo (200, 400, 403, 404) in sporočilo.
    // ---------------------------------------------------------
    public static (int koda, string sporocilo) UrediKomentar(int uid, int komentarId, string? besedilo)
    {
        var napaka = PreveriBesedilo(besedilo, out var ocisceno);
        if (napaka != null) return (400, napaka);

        using var c = Odpri();
        var lastnik = LastnikKomentarja(c, komentarId);
        if (lastnik == null) return (404, "Komentar ne obstaja.");
        if (lastnik != uid) return (403, "Urejate lahko samo svoje komentarje.");

        using var upd = new SqliteCommand(
            "UPDATE KomentarKnjige SET Besedilo=@b, Urejeno=datetime('now') WHERE Id=@id", c);
        upd.Parameters.AddWithValue("@b", ocisceno);
        upd.Parameters.AddWithValue("@id", komentarId);
        upd.ExecuteNonQuery();

        return (200, "Komentar posodobljen.");
    }

    // Brisanje komentarja: lastnik ali zaposleni. Vrne HTTP kodo (200, 403, 404) in sporočilo.
    public static (int koda, string sporocilo) IzbrisiKomentar(int uid, int komentarId, bool jeZaposleni)
    {
        using var c = Odpri();
        var lastnik = LastnikKomentarja(c, komentarId);
        if (lastnik == null) return (404, "Komentar ne obstaja.");
        if (lastnik != uid && !jeZaposleni) return (403, "Izbrišete lahko samo svoje komentarje.");

        using var del = new SqliteCommand("DELETE FROM KomentarKnjige WHERE Id=@id", c);
        del.Parameters.AddWithValue("@id", komentarId);
        del.ExecuteNonQuery();

        return (200, "Komentar izbrisan.");
    }
}
