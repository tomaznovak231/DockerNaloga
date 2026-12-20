using Microsoft.Data.Sqlite;
using System.IO;

namespace DockerNaloga;

public static class Knjiznica
{
    // Ustvari tabele, ki jih uporablja knjižnični del aplikacije.
    public static void Inicializiraj()
    {
        using var povezava = Odpri();
        using var ukaz = new SqliteCommand(@"
            CREATE TABLE IF NOT EXISTS Seznam (
                id_seznam INTEGER PRIMARY KEY AUTOINCREMENT,
                UporabnikId INTEGER NOT NULL,
                KnjigaId INTEGER NOT NULL,
                Tip TEXT NOT NULL,
                FOREIGN KEY (UporabnikId) REFERENCES Uporabnik(Id) ON DELETE CASCADE,
                FOREIGN KEY (KnjigaId) REFERENCES Knjiga(Id) ON DELETE CASCADE
            );

            CREATE TABLE IF NOT EXISTS Rezervacija (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                UporabnikId INTEGER NOT NULL,
                KnjigaId INTEGER NOT NULL,
                Datum TEXT NOT NULL DEFAULT (datetime('now','localtime')),
                Status TEXT NOT NULL DEFAULT 'aktivna',
                FOREIGN KEY (UporabnikId) REFERENCES Uporabnik(Id) ON DELETE CASCADE,
                FOREIGN KEY (KnjigaId) REFERENCES Knjiga(Id) ON DELETE CASCADE
            );

            CREATE TABLE IF NOT EXISTS NastavitveObvestil (
                id_obvestilo INTEGER PRIMARY KEY AUTOINCREMENT,
                UporabnikId INTEGER NOT NULL UNIQUE,
                OpomnikRoka INTEGER NOT NULL DEFAULT 1,
                Priporocila INTEGER NOT NULL DEFAULT 1,
                Rezervacije INTEGER NOT NULL DEFAULT 1,
                FOREIGN KEY (UporabnikId) REFERENCES Uporabnik(Id) ON DELETE CASCADE
            );

            CREATE TABLE IF NOT EXISTS OdkupKnjige (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                UporabnikId INTEGER NOT NULL,
                Naslov TEXT NOT NULL,
                Avtor TEXT NOT NULL,
                Zanr TEXT,
                Leto INTEGER,
                Opis TEXT,
                Slika TEXT,
                OcenjenaVrednost REAL,
                Status TEXT NOT NULL DEFAULT 'oddana',
                FOREIGN KEY (UporabnikId) REFERENCES Uporabnik(Id) ON DELETE CASCADE
            );", povezava);
        ukaz.ExecuteNonQuery();
    }

    private static SqliteConnection Odpri()
    {
        var povezava = new SqliteConnection(Uporabnik.Povezava);
        povezava.Open();
        return povezava;
    }

    // PREGLED IZPOSOJ IN ZGODOVINA
    public static List<object> PregledIzposoj(int uporabnikId)
    {
        var izposoje = new List<object>();

        using var povezava = Odpri();
        using var ukaz = new SqliteCommand(
            @"SELECT i.Id, i.KnjigaId, k.Naslov, k.Avtor,
                     i.DatumIzposoje, i.Rok, i.DatumVrnitve, i.Podaljsano
              FROM Izposoja i
              JOIN Knjiga k ON k.Id = i.KnjigaId
              WHERE i.UporabnikId = @u
              ORDER BY i.DatumIzposoje DESC", povezava);

        ukaz.Parameters.AddWithValue("@u", uporabnikId);

        using var bralnik = ukaz.ExecuteReader();

        while (bralnik.Read())
        {
            izposoje.Add(new
            {
                Id = bralnik.GetInt32(bralnik.GetOrdinal("Id")),
                KnjigaId = bralnik.GetInt32(bralnik.GetOrdinal("KnjigaId")),
                Naslov = bralnik.GetString(bralnik.GetOrdinal("Naslov")),
                Avtor = bralnik.GetString(bralnik.GetOrdinal("Avtor")),
                DatumIzposoje = Convert.ToDateTime(bralnik["DatumIzposoje"]),
                Rok = Convert.ToDateTime(bralnik["Rok"]),
                DatumVrnitve = bralnik.IsDBNull(
                    bralnik.GetOrdinal("DatumVrnitve"))
                    ? (DateTime?)null
                    : Convert.ToDateTime(bralnik["DatumVrnitve"]),
                Podaljsano = Convert.ToBoolean(bralnik["Podaljsano"])
            });
        }

        return izposoje;
    }

    // OPOMNIK O POTEKU ROKA
    public static List<object> PregledObvestil(int uporabnikId)
    {
        var obvestila = new List<object>();

        if (!JeObvestiloOmogoceno(uporabnikId, "rok"))
        {
            return obvestila;
        }

        using var povezava = Odpri();
        using var ukaz = new SqliteCommand(
            @"SELECT i.Id, i.KnjigaId, k.Naslov, k.Avtor,
                     i.Rok,
                     CAST(
                         julianday(date(i.Rok)) -
                         julianday(date('now', 'localtime'))
                         AS INTEGER
                     ) AS DniDoRoka
              FROM Izposoja i
              JOIN Knjiga k ON k.Id = i.KnjigaId
              WHERE i.UporabnikId = @u
                AND i.DatumVrnitve IS NULL
                AND date(i.Rok) <= date('now', 'localtime', '+3 days')
              ORDER BY i.Rok ASC", povezava);

        ukaz.Parameters.AddWithValue("@u", uporabnikId);

        using var bralnik = ukaz.ExecuteReader();

        while (bralnik.Read())
        {
            int dniDoRoka = Convert.ToInt32(bralnik["DniDoRoka"]);

            obvestila.Add(new
            {
                IzposojaId = bralnik.GetInt32(bralnik.GetOrdinal("Id")),
                KnjigaId = bralnik.GetInt32(bralnik.GetOrdinal("KnjigaId")),
                Naslov = bralnik.GetString(bralnik.GetOrdinal("Naslov")),
                Avtor = bralnik.GetString(bralnik.GetOrdinal("Avtor")),
                Rok = Convert.ToDateTime(bralnik["Rok"]),
                DniDoRoka = dniDoRoka,
                Sporocilo = dniDoRoka < 0
                    ? "Rok za vračilo knjige je potekel."
                    : dniDoRoka == 0
                        ? "Rok za vračilo knjige je danes."
                        : "Rok za vračilo knjige se bliža."
            });
        }

        return obvestila;
    }

    // PREGLED SEZNAMA ŽELIM PREBRATI
    public static List<object> PregledSeznama(int uporabnikId)
    {
        var seznam = new List<object>();

        using var povezava = Odpri();
        using var ukaz = new SqliteCommand(
            @"SELECT s.id_seznam, s.KnjigaId, k.Naslov, k.Avtor,
                     k.Zanr, k.Leto, k.Cena
              FROM Seznam s
              JOIN Knjiga k ON k.Id = s.KnjigaId
              WHERE s.UporabnikId = @u
                AND s.Tip = 'zelim_prebrati'
              ORDER BY s.id_seznam DESC", povezava);

        ukaz.Parameters.AddWithValue("@u", uporabnikId);

        using var bralnik = ukaz.ExecuteReader();

        while (bralnik.Read())
        {
            seznam.Add(new
            {
                SeznamId = bralnik.GetInt32(bralnik.GetOrdinal("id_seznam")),
                KnjigaId = bralnik.GetInt32(bralnik.GetOrdinal("KnjigaId")),
                Naslov = bralnik.GetString(bralnik.GetOrdinal("Naslov")),
                Avtor = bralnik.GetString(bralnik.GetOrdinal("Avtor")),
                Zanr = bralnik.IsDBNull(bralnik.GetOrdinal("Zanr"))
                    ? null
                    : bralnik.GetString(bralnik.GetOrdinal("Zanr")),
                Leto = bralnik.IsDBNull(bralnik.GetOrdinal("Leto"))
                    ? (int?)null
                    : Convert.ToInt32(bralnik["Leto"]),
                Cena = Convert.ToDecimal(bralnik["Cena"])
            });
        }

        return seznam;
    }

    // DODAJANJE KNJIGE NA SEZNAM
    public static (bool Uspeh, string Sporocilo) DodajNaSeznam(
        int uporabnikId, int knjigaId)
    {
        using var povezava = Odpri();

        using (var preveriKnjigo = new SqliteCommand(
            "SELECT COUNT(*) FROM Knjiga WHERE Id = @k", povezava))
        {
            preveriKnjigo.Parameters.AddWithValue("@k", knjigaId);

            if (Convert.ToInt32(preveriKnjigo.ExecuteScalar()) == 0)
            {
                return (false, "Knjiga ne obstaja.");
            }
        }

        using (var preveriSeznam = new SqliteCommand(
            @"SELECT COUNT(*) FROM Seznam
              WHERE UporabnikId = @u
                AND KnjigaId = @k
                AND Tip = 'zelim_prebrati'", povezava))
        {
            preveriSeznam.Parameters.AddWithValue("@u", uporabnikId);
            preveriSeznam.Parameters.AddWithValue("@k", knjigaId);

            if (Convert.ToInt32(preveriSeznam.ExecuteScalar()) > 0)
            {
                return (false, "Knjiga je že na seznamu.");
            }
        }

        using var ukaz = new SqliteCommand(
            @"INSERT INTO Seznam (UporabnikId, KnjigaId, Tip)
              VALUES (@u, @k, 'zelim_prebrati')", povezava);

        ukaz.Parameters.AddWithValue("@u", uporabnikId);
        ukaz.Parameters.AddWithValue("@k", knjigaId);

        ukaz.ExecuteNonQuery();

        return (true, "Knjiga je dodana na seznam.");
    }

    // ODSTRANJEVANJE KNJIGE S SEZNAMA
    public static bool OdstraniIzSeznama(int uporabnikId, int seznamId)
    {
        using var povezava = Odpri();

        using var ukaz = new SqliteCommand(
            @"DELETE FROM Seznam
              WHERE id_seznam = @s
                AND UporabnikId = @u
                AND Tip = 'zelim_prebrati'", povezava);

        ukaz.Parameters.AddWithValue("@s", seznamId);
        ukaz.Parameters.AddWithValue("@u", uporabnikId);

        return ukaz.ExecuteNonQuery() > 0;
    }

    // PODALJŠANJE ROKA IZPOSOJE
    public static (bool Uspeh, string Sporocilo) PodaljsajRok(
        int uporabnikId, int izposojaId)
    {
        using var povezava = Odpri();

        DateTime? datumVrnitve;
        DateTime rok;
        bool podaljsano;

        using (var preveri = new SqliteCommand(
            @"SELECT DatumVrnitve, Rok, Podaljsano
              FROM Izposoja
              WHERE Id = @i AND UporabnikId = @u", povezava))
        {
            preveri.Parameters.AddWithValue("@i", izposojaId);
            preveri.Parameters.AddWithValue("@u", uporabnikId);

            using var bralnik = preveri.ExecuteReader();

            if (!bralnik.Read())
            {
                return (false, "Izposoja ne obstaja.");
            }

            datumVrnitve = bralnik.IsDBNull(
                bralnik.GetOrdinal("DatumVrnitve"))
                ? null
                : Convert.ToDateTime(bralnik["DatumVrnitve"]);

            rok = Convert.ToDateTime(bralnik["Rok"]);
            podaljsano = Convert.ToBoolean(bralnik["Podaljsano"]);
        }

        if (datumVrnitve != null)
        {
            return (false, "Izposoja je že zaključena.");
        }

        if (rok.Date < DateTime.Today)
        {
            return (false, "Rok za vračilo je že potekel.");
        }

        if (podaljsano)
        {
            return (false, "Rok izposoje je bil že podaljšan.");
        }

        // Podaljšanje ni dovoljeno, če je knjigo rezerviral drug uporabnik.
        using (var preveriRezervacijo = new SqliteCommand(
            @"SELECT COUNT(*)
              FROM Rezervacija r
              JOIN Izposoja i ON i.KnjigaId = r.KnjigaId
              WHERE i.Id = @i
                AND r.UporabnikId <> @u
                AND r.Status = 'aktivna'", povezava))
        {
            preveriRezervacijo.Parameters.AddWithValue("@i", izposojaId);
            preveriRezervacijo.Parameters.AddWithValue("@u", uporabnikId);

            if (Convert.ToInt32(preveriRezervacijo.ExecuteScalar()) > 0)
            {
                return (false, "Roka ni mogoče podaljšati, ker je knjigo rezerviral drug uporabnik.");
            }
        }

        using var ukaz = new SqliteCommand(
            @"UPDATE Izposoja
              SET Rok = date(Rok, '+14 days'),
                  Podaljsano = 1
              WHERE Id = @i
                AND UporabnikId = @u
                AND DatumVrnitve IS NULL
                AND Podaljsano = 0
                AND date(Rok) >= date('now', 'localtime')",
            povezava);

        ukaz.Parameters.AddWithValue("@i", izposojaId);
        ukaz.Parameters.AddWithValue("@u", uporabnikId);

        if (ukaz.ExecuteNonQuery() == 0)
        {
            return (false, "Roka izposoje ni bilo mogoče podaljšati.");
        }

        return (true, "Rok izposoje je podaljšan za 14 dni.");
    }

    // IZPOSOJA KNJIGE
    public static (bool Uspeh, string Sporocilo) IzposodiKnjigo(
        int uporabnikId, int knjigaId)
    {
        using var povezava = Odpri();
        using var transakcija = povezava.BeginTransaction();

        int kosov;

        using (var preveri = new SqliteCommand(
            "SELECT Kosov FROM Knjiga WHERE Id = @k",
            povezava, transakcija))
        {
            preveri.Parameters.AddWithValue("@k", knjigaId);
            var rezultat = preveri.ExecuteScalar();

            if (rezultat == null)
            {
                transakcija.Rollback();
                return (false, "Knjiga ne obstaja.");
            }

            kosov = Convert.ToInt32(rezultat);
        }

        if (kosov < 1)
        {
            transakcija.Rollback();
            return (false, "Knjiga trenutno ni na voljo za izposojo.");
        }

        using (var zmanjsaj = new SqliteCommand(
            @"UPDATE Knjiga
              SET Kosov = Kosov - 1
              WHERE Id = @k AND Kosov >= 1",
            povezava, transakcija))
        {
            zmanjsaj.Parameters.AddWithValue("@k", knjigaId);

            if (zmanjsaj.ExecuteNonQuery() == 0)
            {
                transakcija.Rollback();
                return (false, "Knjiga trenutno ni na voljo za izposojo.");
            }
        }

        using (var vstavi = new SqliteCommand(
            @"INSERT INTO Izposoja (UporabnikId, KnjigaId, DatumIzposoje, Rok)
              VALUES (@u, @k, date('now','localtime'), date('now','localtime','+14 days'))",
            povezava, transakcija))
        {
            vstavi.Parameters.AddWithValue("@u", uporabnikId);
            vstavi.Parameters.AddWithValue("@k", knjigaId);
            vstavi.ExecuteNonQuery();
        }

        transakcija.Commit();

        return (true, "Knjiga je izposojena. Rok vračila je čez 14 dni.");
    }

    // VRAČILO KNJIGE
    public static (bool Uspeh, string Sporocilo) VrniKnjigo(
        int uporabnikId, int izposojaId)
    {
        using var povezava = Odpri();
        using var transakcija = povezava.BeginTransaction();

        int knjigaId;

        using (var preveri = new SqliteCommand(
            @"SELECT KnjigaId, DatumVrnitve
              FROM Izposoja
              WHERE Id = @i AND UporabnikId = @u",
            povezava, transakcija))
        {
            preveri.Parameters.AddWithValue("@i", izposojaId);
            preveri.Parameters.AddWithValue("@u", uporabnikId);

            using var bralnik = preveri.ExecuteReader();

            if (!bralnik.Read())
            {
                transakcija.Rollback();
                return (false, "Izposoja ne obstaja.");
            }

            if (!bralnik.IsDBNull(bralnik.GetOrdinal("DatumVrnitve")))
            {
                transakcija.Rollback();
                return (false, "Knjiga je že vrnjena.");
            }

            knjigaId = bralnik.GetInt32(bralnik.GetOrdinal("KnjigaId"));
        }

        using (var vrni = new SqliteCommand(
            @"UPDATE Izposoja
              SET DatumVrnitve = date('now', 'localtime')
              WHERE Id = @i
                AND UporabnikId = @u
                AND DatumVrnitve IS NULL",
            povezava, transakcija))
        {
            vrni.Parameters.AddWithValue("@i", izposojaId);
            vrni.Parameters.AddWithValue("@u", uporabnikId);

            if (vrni.ExecuteNonQuery() == 0)
            {
                transakcija.Rollback();
                return (false, "Knjige ni bilo mogoče vrniti.");
            }
        }

        using (var povecaj = new SqliteCommand(
            @"UPDATE Knjiga
              SET Kosov = Kosov + 1
              WHERE Id = @k",
            povezava, transakcija))
        {
            povecaj.Parameters.AddWithValue("@k", knjigaId);

            if (povecaj.ExecuteNonQuery() == 0)
            {
                transakcija.Rollback();
                return (false, "Knjige ni bilo mogoče vrniti.");
            }
        }

        transakcija.Commit();

        return (true, "Knjiga je uspešno vrnjena.");
    }

    // REZERVACIJA KNJIGE
    public static (bool Uspeh, string Sporocilo) RezervirajKnjigo(
        int uporabnikId, int knjigaId)
    {
        using var povezava = Odpri();

        int kosov;

        using (var preveriKnjigo = new SqliteCommand(
            "SELECT Kosov FROM Knjiga WHERE Id = @k", povezava))
        {
            preveriKnjigo.Parameters.AddWithValue("@k", knjigaId);
            var rezultat = preveriKnjigo.ExecuteScalar();

            if (rezultat == null)
            {
                return (false, "Knjiga ne obstaja.");
            }

            kosov = Convert.ToInt32(rezultat);
        }

        if (kosov > 0)
        {
            return (false, "Knjiga je trenutno na voljo in je ni treba rezervirati.");
        }

        using (var preveriRezervacijo = new SqliteCommand(
            @"SELECT COUNT(*) FROM Rezervacija
              WHERE UporabnikId = @u
                AND KnjigaId = @k
                AND Status = 'aktivna'",
            povezava))
        {
            preveriRezervacijo.Parameters.AddWithValue("@u", uporabnikId);
            preveriRezervacijo.Parameters.AddWithValue("@k", knjigaId);

            if (Convert.ToInt32(preveriRezervacijo.ExecuteScalar()) > 0)
            {
                return (false, "Za to knjigo že imate aktivno rezervacijo.");
            }
        }

        using var ukaz = new SqliteCommand(
            @"INSERT INTO Rezervacija (UporabnikId, KnjigaId, Status)
              VALUES (@u, @k, 'aktivna')", povezava);

        ukaz.Parameters.AddWithValue("@u", uporabnikId);
        ukaz.Parameters.AddWithValue("@k", knjigaId);

        ukaz.ExecuteNonQuery();

        return (true, "Rezervacija knjige je uspešno oddana.");
    }

    // PREGLED REZERVACIJ
    public static List<object> PregledRezervacij(int uporabnikId)
    {
        var rezervacije = new List<object>();

        using var povezava = Odpri();
        using var ukaz = new SqliteCommand(
            @"SELECT r.Id, r.KnjigaId, k.Naslov, k.Avtor,
                     r.Datum, r.Status
              FROM Rezervacija r
              JOIN Knjiga k ON k.Id = r.KnjigaId
              WHERE r.UporabnikId = @u
              ORDER BY r.Datum DESC",
            povezava);

        ukaz.Parameters.AddWithValue("@u", uporabnikId);

        using var bralnik = ukaz.ExecuteReader();

        while (bralnik.Read())
        {
            rezervacije.Add(new
            {
                Id = bralnik.GetInt32(bralnik.GetOrdinal("Id")),
                KnjigaId = bralnik.GetInt32(bralnik.GetOrdinal("KnjigaId")),
                Naslov = bralnik.GetString(bralnik.GetOrdinal("Naslov")),
                Avtor = bralnik.GetString(bralnik.GetOrdinal("Avtor")),
                Datum = Convert.ToDateTime(bralnik["Datum"]),
                Status = bralnik.GetString(bralnik.GetOrdinal("Status"))
            });
        }

        return rezervacije;
    }

    // PREGLED NASTAVITEV OBVESTIL
    public static object PregledNastavitevObvestil(int uporabnikId)
    {
        using var povezava = Odpri();

        using (var preveri = new SqliteCommand(
            @"SELECT OpomnikRoka, Priporocila, Rezervacije
              FROM NastavitveObvestil
              WHERE UporabnikId = @u
              LIMIT 1",
            povezava))
        {
            preveri.Parameters.AddWithValue("@u", uporabnikId);

            using var bralnik = preveri.ExecuteReader();

            if (bralnik.Read())
            {
                return new
                {
                    OpomnikRoka = Convert.ToBoolean(bralnik["OpomnikRoka"]),
                    Priporocila = Convert.ToBoolean(bralnik["Priporocila"]),
                    Rezervacije = Convert.ToBoolean(bralnik["Rezervacije"])
                };
            }
        }

        using var vstavi = new SqliteCommand(
            @"INSERT INTO NastavitveObvestil
                (UporabnikId, OpomnikRoka, Priporocila, Rezervacije)
              VALUES (@u, 1, 1, 1)",
            povezava);

        vstavi.Parameters.AddWithValue("@u", uporabnikId);
        vstavi.ExecuteNonQuery();

        return new
        {
            OpomnikRoka = true,
            Priporocila = true,
            Rezervacije = true
        };
    }

    // SHRANJEVANJE NASTAVITEV OBVESTIL
    public static (bool Uspeh, string Sporocilo) ShraniNastavitveObvestil(
        int uporabnikId, bool opomnikRoka, bool priporocila, bool rezervacije)
    {
        using var povezava = Odpri();

        int? nastavitevId = null;

        using (var preveri = new SqliteCommand(
            @"SELECT id_obvestilo
              FROM NastavitveObvestil
              WHERE UporabnikId = @u
              LIMIT 1",
            povezava))
        {
            preveri.Parameters.AddWithValue("@u", uporabnikId);
            var rezultat = preveri.ExecuteScalar();

            if (rezultat != null)
            {
                nastavitevId = Convert.ToInt32(rezultat);
            }
        }

        if (nastavitevId != null)
        {
            using var ukaz = new SqliteCommand(
                @"UPDATE NastavitveObvestil
                  SET OpomnikRoka = @o,
                      Priporocila = @p,
                      Rezervacije = @r
                  WHERE id_obvestilo = @i",
                povezava);

            ukaz.Parameters.AddWithValue("@o", opomnikRoka ? 1 : 0);
            ukaz.Parameters.AddWithValue("@p", priporocila ? 1 : 0);
            ukaz.Parameters.AddWithValue("@r", rezervacije ? 1 : 0);
            ukaz.Parameters.AddWithValue("@i", nastavitevId.Value);

            ukaz.ExecuteNonQuery();
        }
        else
        {
            using var ukaz = new SqliteCommand(
                @"INSERT INTO NastavitveObvestil
                    (UporabnikId, OpomnikRoka, Priporocila, Rezervacije)
                  VALUES (@u, @o, @p, @r)",
                povezava);

            ukaz.Parameters.AddWithValue("@u", uporabnikId);
            ukaz.Parameters.AddWithValue("@o", opomnikRoka ? 1 : 0);
            ukaz.Parameters.AddWithValue("@p", priporocila ? 1 : 0);
            ukaz.Parameters.AddWithValue("@r", rezervacije ? 1 : 0);

            ukaz.ExecuteNonQuery();
        }

        return (true, "Nastavitve obvestil so shranjene.");
    }

    // PREVERJANJE, ALI JE DOLOČENA VRSTA OBVESTILA VKLOPLJENA
    public static bool JeObvestiloOmogoceno(int uporabnikId, string vrsta)
    {
        using var povezava = Odpri();

        string stolpec;

        if (vrsta == "rok")
        {
            stolpec = "OpomnikRoka";
        }
        else if (vrsta == "priporocila")
        {
            stolpec = "Priporocila";
        }
        else if (vrsta == "rezervacije")
        {
            stolpec = "Rezervacije";
        }
        else
        {
            return false;
        }

        using var ukaz = new SqliteCommand(
            $@"SELECT {stolpec}
               FROM NastavitveObvestil
               WHERE UporabnikId = @u
               LIMIT 1",
            povezava);

        ukaz.Parameters.AddWithValue("@u", uporabnikId);
        var rezultat = ukaz.ExecuteScalar();

        return rezultat == null || Convert.ToBoolean(rezultat);
    }

    // PREGLED KONTAKTNIH PODATKOV PODJETJA IN ZAPOSLENIH
    public static object PregledKontaktov()
    {
        var zaposleni = new List<object>();

        using var povezava = Odpri();
        using var ukaz = new SqliteCommand(
            @"SELECT Ime, Priimek, Email
              FROM Uporabnik
              WHERE Vloga IN ('zaposleni', 'administrator')
              ORDER BY Priimek, Ime",
            povezava);

        using var bralnik = ukaz.ExecuteReader();

        while (bralnik.Read())
        {
            zaposleni.Add(new
            {
                Ime = bralnik.GetString(bralnik.GetOrdinal("Ime")),
                Priimek = bralnik.GetString(bralnik.GetOrdinal("Priimek")),
                Email = bralnik.GetString(bralnik.GetOrdinal("Email"))
            });
        }

        return new
        {
            Podjetje = new
            {
                Ime = "Knjižnica d.o.o.",
                Email = "info@primer.si",
                Telefon = "+386 1 000 00 00"
            },
            Zaposleni = zaposleni
        };
    }

    // PRIPOROČILA KNJIG GLEDE NA PREBRANE KNJIGE
    public static List<object> PriporocilaKnjig(int uporabnikId)
    {
        var priporocila = new List<object>();

        // Preverimo, ali ima uporabnik vklopljena priporočila.
        if (!JeObvestiloOmogoceno(uporabnikId, "priporocila"))
        {
            return priporocila;
        }

        using var povezava = Odpri();

        // Preverimo, ali ima uporabnik vsaj eno prebrano knjigo.
        using (var preveri = new SqliteCommand(
            @"SELECT COUNT(*)
              FROM Seznam
              WHERE UporabnikId = @u
                AND Tip = 'prebrano'",
            povezava))
        {
            preveri.Parameters.AddWithValue("@u", uporabnikId);

            if (Convert.ToInt32(preveri.ExecuteScalar()) == 0)
            {
                return priporocila;
            }
        }

        // Poiščemo knjige z enakimi žanri kot prebrane knjige.
        // Knjige, ki jih uporabnik že ima na katerem koli seznamu,
        // iz priporočil izključimo.
        using var ukaz = new SqliteCommand(
            @"SELECT DISTINCT k.Id, k.Naslov, k.Avtor,
                     k.Zanr, k.Leto, k.Opis, k.Cena, k.Slika
              FROM Knjiga k
              WHERE k.Zanr IN (
                  SELECT DISTINCT prebrane.Zanr
                  FROM Seznam s
                  JOIN Knjiga prebrane ON prebrane.Id = s.KnjigaId
                  WHERE s.UporabnikId = @u
                    AND s.Tip = 'prebrano'
                    AND prebrane.Zanr IS NOT NULL
              )
              AND NOT EXISTS (
                  SELECT 1
                  FROM Seznam s2
                  WHERE s2.UporabnikId = @u
                    AND s2.KnjigaId = k.Id
              )
              ORDER BY k.Naslov",
            povezava);

        ukaz.Parameters.AddWithValue("@u", uporabnikId);

        using var bralnik = ukaz.ExecuteReader();

        while (bralnik.Read())
        {
            priporocila.Add(new
            {
                KnjigaId = bralnik.GetInt32(bralnik.GetOrdinal("Id")),
                Naslov = bralnik.GetString(bralnik.GetOrdinal("Naslov")),
                Avtor = bralnik.GetString(bralnik.GetOrdinal("Avtor")),
                Zanr = bralnik.IsDBNull(bralnik.GetOrdinal("Zanr"))
                    ? null
                    : bralnik.GetString(bralnik.GetOrdinal("Zanr")),
                Leto = bralnik.IsDBNull(bralnik.GetOrdinal("Leto"))
                    ? (int?)null
                    : Convert.ToInt32(bralnik["Leto"]),
                Opis = bralnik.IsDBNull(bralnik.GetOrdinal("Opis"))
                    ? null
                    : bralnik.GetString(bralnik.GetOrdinal("Opis")),
                Cena = Convert.ToDecimal(bralnik["Cena"]),
                Slika = bralnik.IsDBNull(bralnik.GetOrdinal("Slika"))
                    ? null
                    : bralnik.GetString(bralnik.GetOrdinal("Slika"))
            });
        }

        return priporocila;
    }

    // ODDAJA LASTNE KNJIGE V ODKUP
    public static (bool Uspeh, string Sporocilo) OddajSvojoKnjigo(
        int uporabnikId,
        string naslov,
        string avtor,
        string? zanr,
        int? leto,
        string? opis,
        byte[]? fotografija,
        string? imeDatoteke)
    {
        if (string.IsNullOrWhiteSpace(naslov) ||
            string.IsNullOrWhiteSpace(avtor))
        {
            return (false, "Naslov in avtor knjige sta obvezna.");
        }

        string? potSlike = null;

        // Shranimo fotografijo, če jo je uporabnik priložil.
        if (fotografija != null && fotografija.Length > 0)
        {
            string koncnica = Path.GetExtension(imeDatoteke ?? "").ToLower();

            string[] dovoljeneKoncnice = { ".jpg", ".jpeg", ".png", ".webp" };

            if (!dovoljeneKoncnice.Contains(koncnica))
            {
                return (false, "Fotografija mora biti v formatu JPG, JPEG, PNG ali WEBP.");
            }

            // Fotografije shranimo v mapo wwwroot/slike/odkupi.
            string mapa = Path.Combine(
                Directory.GetCurrentDirectory(),
                "wwwroot",
                "slike",
                "odkupi");

            Directory.CreateDirectory(mapa);

            string novoIme = Guid.NewGuid().ToString() + koncnica;
            string polnaPot = Path.Combine(mapa, novoIme);

            File.WriteAllBytes(polnaPot, fotografija);

            potSlike = "/slike/odkupi/" + novoIme;
        }

        try
        {
            using var povezava = Odpri();

            using var ukaz = new SqliteCommand(
                @"INSERT INTO OdkupKnjige
                    (UporabnikId, Naslov, Avtor, Zanr, Leto,
                     Opis, Slika, Status)
                  VALUES
                    (@u, @n, @a, @z, @l, @o, @s, 'oddana')",
                povezava);

            ukaz.Parameters.AddWithValue("@u", uporabnikId);
            ukaz.Parameters.AddWithValue("@n", naslov.Trim());
            ukaz.Parameters.AddWithValue("@a", avtor.Trim());
            ukaz.Parameters.AddWithValue("@z",
                string.IsNullOrWhiteSpace(zanr) ? DBNull.Value : zanr.Trim());
            ukaz.Parameters.AddWithValue("@l",
                leto.HasValue ? leto.Value : DBNull.Value);
            ukaz.Parameters.AddWithValue("@o",
                string.IsNullOrWhiteSpace(opis) ? DBNull.Value : opis.Trim());
            ukaz.Parameters.AddWithValue("@s",
                potSlike == null ? DBNull.Value : potSlike);

            ukaz.ExecuteNonQuery();

            return (true, "Ponudba knjige je bila uspešno oddana.");
        }
        catch
        {
            // Če shranjevanje ponudbe ni uspelo, odstranimo tudi fotografijo.
            if (potSlike != null)
            {
                string polnaPot = Path.Combine(
                    Directory.GetCurrentDirectory(),
                    "wwwroot",
                    potSlike.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));

                if (File.Exists(polnaPot))
                {
                    File.Delete(polnaPot);
                }
            }

            throw;
        }
    }

    // PREGLED ODDANIH KNJIG UPORABNIKA
    public static List<object> PregledOddanihKnjig(int uporabnikId)
    {
        var oddaneKnjige = new List<object>();

        using var povezava = Odpri();
        using var ukaz = new SqliteCommand(
            @"SELECT Id, Naslov, Avtor, Zanr, Leto,
                     Opis, Slika, OcenjenaVrednost, Status
              FROM OdkupKnjige
              WHERE UporabnikId = @u
              ORDER BY Id DESC",
            povezava);

        ukaz.Parameters.AddWithValue("@u", uporabnikId);

        using var bralnik = ukaz.ExecuteReader();

        while (bralnik.Read())
        {
            oddaneKnjige.Add(new
            {
                Id = bralnik.GetInt32(bralnik.GetOrdinal("Id")),
                Naslov = bralnik.GetString(bralnik.GetOrdinal("Naslov")),
                Avtor = bralnik.GetString(bralnik.GetOrdinal("Avtor")),
                Zanr = bralnik.IsDBNull(bralnik.GetOrdinal("Zanr"))
                    ? null
                    : bralnik.GetString(bralnik.GetOrdinal("Zanr")),
                Leto = bralnik.IsDBNull(bralnik.GetOrdinal("Leto"))
                    ? (int?)null
                    : Convert.ToInt32(bralnik["Leto"]),
                Opis = bralnik.IsDBNull(bralnik.GetOrdinal("Opis"))
                    ? null
                    : bralnik.GetString(bralnik.GetOrdinal("Opis")),
                Slika = bralnik.IsDBNull(bralnik.GetOrdinal("Slika"))
                    ? null
                    : bralnik.GetString(bralnik.GetOrdinal("Slika")),
                OcenjenaVrednost = bralnik.IsDBNull(
                    bralnik.GetOrdinal("OcenjenaVrednost"))
                    ? (decimal?)null
                    : Convert.ToDecimal(bralnik["OcenjenaVrednost"]),
                Status = bralnik.GetString(bralnik.GetOrdinal("Status"))
            });
        }

        return oddaneKnjige;
    }

    // PREGLED SEZNAMA PREBRANIH KNJIG
    public static List<object> PregledPrebranih(int uporabnikId)
    {
        var seznam = new List<object>();
        using var povezava = Odpri();
        using var ukaz = new SqliteCommand(
            @"SELECT s.id_seznam, s.KnjigaId, k.Naslov, k.Avtor, k.Zanr, k.Leto
              FROM Seznam s JOIN Knjiga k ON k.Id = s.KnjigaId
              WHERE s.UporabnikId = @u AND s.Tip = 'prebrano'
              ORDER BY s.id_seznam DESC", povezava);
        ukaz.Parameters.AddWithValue("@u", uporabnikId);
        using var bralnik = ukaz.ExecuteReader();
        while (bralnik.Read())
        {
            seznam.Add(new
            {
                SeznamId = bralnik.GetInt32(bralnik.GetOrdinal("id_seznam")),
                KnjigaId = bralnik.GetInt32(bralnik.GetOrdinal("KnjigaId")),
                Naslov = bralnik.GetString(bralnik.GetOrdinal("Naslov")),
                Avtor = bralnik.GetString(bralnik.GetOrdinal("Avtor")),
                Zanr = bralnik.IsDBNull(bralnik.GetOrdinal("Zanr")) ? null : bralnik.GetString(bralnik.GetOrdinal("Zanr")),
                Leto = bralnik.IsDBNull(bralnik.GetOrdinal("Leto")) ? (int?)null : Convert.ToInt32(bralnik["Leto"])
            });
        }
        return seznam;
    }

    // DODAJANJE KNJIGE NA SEZNAM PREBRANIH
    public static (bool Uspeh, string Sporocilo) DodajNaPrebrane(int uporabnikId, int knjigaId)
    {
        using var povezava = Odpri();
        using (var preveri = new SqliteCommand("SELECT COUNT(*) FROM Knjiga WHERE Id = @k", povezava))
        {
            preveri.Parameters.AddWithValue("@k", knjigaId);
            if (Convert.ToInt32(preveri.ExecuteScalar()) == 0) return (false, "Knjiga ne obstaja.");
        }
        using (var preveri = new SqliteCommand(
            "SELECT COUNT(*) FROM Seznam WHERE UporabnikId = @u AND KnjigaId = @k AND Tip = 'prebrano'", povezava))
        {
            preveri.Parameters.AddWithValue("@u", uporabnikId);
            preveri.Parameters.AddWithValue("@k", knjigaId);
            if (Convert.ToInt32(preveri.ExecuteScalar()) > 0) return (false, "Knjiga je že na seznamu prebranih.");
        }
        using var ukaz = new SqliteCommand(
            "INSERT INTO Seznam (UporabnikId, KnjigaId, Tip) VALUES (@u, @k, 'prebrano')", povezava);
        ukaz.Parameters.AddWithValue("@u", uporabnikId);
        ukaz.Parameters.AddWithValue("@k", knjigaId);
        ukaz.ExecuteNonQuery();
        return (true, "Knjiga je dodana na seznam prebranih.");
    }

    // ODSTRANJEVANJE KNJIGE S SEZNAMA PREBRANIH
    public static bool OdstraniIzPrebranih(int uporabnikId, int seznamId)
    {
        using var povezava = Odpri();
        using var ukaz = new SqliteCommand(
            "DELETE FROM Seznam WHERE id_seznam = @s AND UporabnikId = @u AND Tip = 'prebrano'", povezava);
        ukaz.Parameters.AddWithValue("@s", seznamId);
        ukaz.Parameters.AddWithValue("@u", uporabnikId);
        return ukaz.ExecuteNonQuery() > 0;
    }

}
