
using Microsoft.Data.Sqlite;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;
using System.IO;

namespace DockerNaloga.Tests;

[TestClass]
public class KnjiznicaTests
{
    private int _uporabnikId;
    private int _knjigaId;
    private readonly List<int> _dodatniUporabniki = new();
    private readonly List<int> _dodatneKnjige = new();

    private string Povezava => Uporabnik.Povezava;

    // ----- POMOŽNE METODE -----

    [TestInitialize]
    public void Zacetek()
    {
        using var povezava = new SqliteConnection(Povezava);
        povezava.Open();

        using var ukaz = new SqliteCommand(@"
            INSERT INTO Uporabnik
                (Ime, Priimek, Email, GesloHash, Vloga)
            VALUES
                ('Test', 'Uporabnik', @email, 'testhash', 'stranka');

            SELECT last_insert_rowid();
        ", povezava);

        ukaz.Parameters.AddWithValue(
            "@email", $"test-{Guid.NewGuid()}@test.si");

        _uporabnikId = Convert.ToInt32(ukaz.ExecuteScalar());

        using var knjiga = new SqliteCommand(@"
            INSERT INTO Knjiga
                (Naslov, Avtor, Zanr, Leto, Opis, Cena, KosovIzposoja)
            VALUES
                ('Testna knjiga', 'Testni avtor', 'Fantazija',
                 2024, 'Opis knjige', 15.50, 1);

            SELECT last_insert_rowid();
        ", povezava);

        _knjigaId = Convert.ToInt32(knjiga.ExecuteScalar());
    }

    [TestCleanup]
    public void Konec()
    {
        using var povezava = new SqliteConnection(Povezava);
        povezava.Open();

        // Najprej shranimo poti do fotografij, da jih lahko izbrišemo.
        var fotografije = new List<string>();

        using (var preberiFotografije = new SqliteCommand(
            "SELECT Slika FROM OdkupKnjige WHERE UporabnikId = @u",
            povezava))
        {
            preberiFotografije.Parameters.AddWithValue("@u", _uporabnikId);

            using var bralnik = preberiFotografije.ExecuteReader();

            while (bralnik.Read())
            {
                if (bralnik["Slika"] != DBNull.Value)
                {
                    fotografije.Add(Convert.ToString(bralnik["Slika"])!);
                }
            }
        }

        using var ukaz = new SqliteCommand(@"
            DELETE FROM OdkupKnjige WHERE UporabnikId = @u;
            DELETE FROM Izposoja WHERE UporabnikId = @u;
            DELETE FROM Rezervacija WHERE UporabnikId = @u;
            DELETE FROM Seznam WHERE UporabnikId = @u;
            DELETE FROM NastavitveObvestil WHERE UporabnikId = @u;
            DELETE FROM Knjiga WHERE Id = @k;
            DELETE FROM Uporabnik WHERE Id = @u;
        ", povezava);

        ukaz.Parameters.AddWithValue("@u", _uporabnikId);
        ukaz.Parameters.AddWithValue("@k", _knjigaId);
        ukaz.ExecuteNonQuery();

        // Izbrišemo dodatne testne knjige.
        foreach (int knjigaId in _dodatneKnjige)
        {
            using var brisiKnjigo = new SqliteCommand(
                "DELETE FROM Knjiga WHERE Id = @k",
                povezava);

            brisiKnjigo.Parameters.AddWithValue("@k", knjigaId);
            brisiKnjigo.ExecuteNonQuery();
        }

        // Izbrišemo dodatne testne uporabnike.
        foreach (int uporabnikId in _dodatniUporabniki)
        {
            using var brisi = new SqliteCommand(@"
                DELETE FROM Izposoja WHERE UporabnikId = @u;
                DELETE FROM Rezervacija WHERE UporabnikId = @u;
                DELETE FROM Seznam WHERE UporabnikId = @u;
                DELETE FROM NastavitveObvestil WHERE UporabnikId = @u;
                DELETE FROM OdkupKnjige WHERE UporabnikId = @u;
                DELETE FROM Uporabnik WHERE Id = @u;
            ", povezava);

            brisi.Parameters.AddWithValue("@u", uporabnikId);
            brisi.ExecuteNonQuery();
        }

        // Izbrišemo fotografije, ki so bile ustvarjene med testi.
        foreach (string fotografija in fotografije)
        {
            string pot = Path.Combine(
                Directory.GetCurrentDirectory(),
                "wwwroot",
                fotografija.TrimStart('/').Replace(
                    '/', Path.DirectorySeparatorChar));

            if (File.Exists(pot))
            {
                File.Delete(pot);
            }
        }
    }

    private int DodajIzposojo(
        DateTime rok,
        DateTime? datumVrnitve = null,
        bool podaljsano = false)
    {
        using var povezava = new SqliteConnection(Povezava);
        povezava.Open();

        using var ukaz = new SqliteCommand(@"
            INSERT INTO Izposoja
                (UporabnikId, KnjigaId, DatumIzposoje,
                 Rok, DatumVrnitve, Podaljsano)
            VALUES
                (@u, @k, @datum, @rok, @vrnitev, @podaljsano);

            SELECT last_insert_rowid();
        ", povezava);

        ukaz.Parameters.AddWithValue("@u", _uporabnikId);
        ukaz.Parameters.AddWithValue("@k", _knjigaId);
        ukaz.Parameters.AddWithValue(
            "@datum", DateTime.Today.ToString("yyyy-MM-dd"));
        ukaz.Parameters.AddWithValue(
            "@rok", rok.ToString("yyyy-MM-dd"));
        ukaz.Parameters.AddWithValue(
            "@vrnitev",
            datumVrnitve.HasValue
                ? datumVrnitve.Value.ToString("yyyy-MM-dd")
                : DBNull.Value);
        ukaz.Parameters.AddWithValue(
            "@podaljsano", podaljsano ? 1 : 0);

        return Convert.ToInt32(ukaz.ExecuteScalar());
    }

    private int DodajNaSeznam(string tip)
    {
        return DodajNaSeznam(_knjigaId, tip);
    }

    private int DodajNaSeznam(int knjigaId, string tip)
    {
        using var povezava = new SqliteConnection(Povezava);
        povezava.Open();

        using var ukaz = new SqliteCommand(@"
            INSERT INTO Seznam (UporabnikId, KnjigaId, Tip)
            VALUES (@u, @k, @tip);

            SELECT last_insert_rowid();
        ", povezava);

        ukaz.Parameters.AddWithValue("@u", _uporabnikId);
        ukaz.Parameters.AddWithValue("@k", knjigaId);
        ukaz.Parameters.AddWithValue("@tip", tip);

        return Convert.ToInt32(ukaz.ExecuteScalar());
    }

    private int DodajKnjigo(string naslov, string zanr)
    {
        using var povezava = new SqliteConnection(Povezava);
        povezava.Open();

        using var ukaz = new SqliteCommand(@"
            INSERT INTO Knjiga
                (Naslov, Avtor, Zanr, Leto, Opis, Cena, KosovIzposoja)
            VALUES
                (@naslov, 'Testni avtor', @zanr,
                 2024, 'Opis knjige', 15.50, 1);

            SELECT last_insert_rowid();
        ", povezava);

        ukaz.Parameters.AddWithValue("@naslov", naslov);
        ukaz.Parameters.AddWithValue("@zanr", zanr);

        int knjigaId = Convert.ToInt32(ukaz.ExecuteScalar());
        _dodatneKnjige.Add(knjigaId);

        return knjigaId;
    }

    private void NastaviKosovIzposoja(int kolicina)
    {
        using var povezava = new SqliteConnection(Povezava);
        povezava.Open();

        using var ukaz = new SqliteCommand(
            "UPDATE Knjiga SET KosovIzposoja = @k WHERE Id = @id",
            povezava);

        ukaz.Parameters.AddWithValue("@k", kolicina);
        ukaz.Parameters.AddWithValue("@id", _knjigaId);
        ukaz.ExecuteNonQuery();
    }

    private int DodajUporabnika(string vloga)
    {
        using var povezava = new SqliteConnection(Povezava);
        povezava.Open();

        using var ukaz = new SqliteCommand(@"
            INSERT INTO Uporabnik
                (Ime, Priimek, Email, GesloHash, Vloga)
            VALUES
                ('Testni', 'Zaposleni', @email, 'testhash', @vloga);

            SELECT last_insert_rowid();
        ", povezava);

        ukaz.Parameters.AddWithValue(
            "@email", $"test-{Guid.NewGuid()}@test.si");
        ukaz.Parameters.AddWithValue("@vloga", vloga);

        int uporabnikId = Convert.ToInt32(ukaz.ExecuteScalar());
        _dodatniUporabniki.Add(uporabnikId);

        return uporabnikId;
    }

    private object? Lastnost(object objekt, string ime)
    {
        return objekt.GetType().GetProperty(ime)?.GetValue(objekt);
    }

    // ----- PREGLED IZPOSOJ IN ZGODOVINA -----

    [TestMethod]
    public void PregledIzposoj_VrneIzposojeUporabnika()
    {
        DodajIzposojo(DateTime.Today.AddDays(7));

        DodajIzposojo(
            DateTime.Today.AddDays(-2),
            DateTime.Today.AddDays(-1));

        var rezultat = Knjiznica.PregledIzposoj(_uporabnikId);

        Assert.AreEqual(2, rezultat.Count);
    }

    [TestMethod]
    public void PregledIzposoj_PrazenSeznam()
    {
        var rezultat = Knjiznica.PregledIzposoj(_uporabnikId);

        Assert.AreEqual(0, rezultat.Count);
    }

    // ----- OPOMNIK O POTEKU ROKA -----

    [TestMethod]
    public void PregledObvestil_VrneZapadleInBliznjeRoke()
    {
        DodajIzposojo(DateTime.Today.AddDays(-2));
        DodajIzposojo(DateTime.Today.AddDays(2));
        DodajIzposojo(DateTime.Today.AddDays(5));

        DodajIzposojo(
            DateTime.Today.AddDays(1),
            DateTime.Today);

        var rezultat = Knjiznica.PregledObvestil(_uporabnikId);

        Assert.AreEqual(2, rezultat.Count);
    }

    [TestMethod]
    public void PregledObvestil_VrneRokKiPoteceDanes()
    {
        DodajIzposojo(DateTime.Today);

        var rezultat = Knjiznica.PregledObvestil(_uporabnikId);

        Assert.AreEqual(1, rezultat.Count);
        Assert.AreEqual(
            "Rok za vračilo knjige je danes.",
            Lastnost(rezultat[0], "Sporocilo"));
    }

    [TestMethod]
    public void PregledObvestil_PraznoCeSoOpomnikiIzklopljeni()
    {
        Knjiznica.ShraniNastavitveObvestil(
            _uporabnikId, false, true, true);

        DodajIzposojo(DateTime.Today.AddDays(1));

        var rezultat = Knjiznica.PregledObvestil(_uporabnikId);

        Assert.AreEqual(0, rezultat.Count);
    }

    [TestMethod]
    public void PregledObvestil_PrazenSeznam()
    {
        var rezultat = Knjiznica.PregledObvestil(_uporabnikId);

        Assert.AreEqual(0, rezultat.Count);
    }

    // ----- SEZNAM ŽELIM PREBRATI -----

    [TestMethod]
    public void PregledSeznama_VrneSamoZelimPrebrati()
    {
        DodajNaSeznam("zelim_prebrati");
        DodajNaSeznam("prebrano");

        var rezultat = Knjiznica.PregledSeznama(_uporabnikId);

        Assert.AreEqual(1, rezultat.Count);
    }

    [TestMethod]
    public void PregledSeznama_PrazenSeznam()
    {
        var rezultat = Knjiznica.PregledSeznama(_uporabnikId);

        Assert.AreEqual(0, rezultat.Count);
    }

    [TestMethod]
    public void DodajNaSeznam_DodaKnjigo()
    {
        var rezultat = Knjiznica.DodajNaSeznam(
            _uporabnikId, _knjigaId);

        Assert.IsTrue(rezultat.Uspeh);
        Assert.AreEqual(
            "Knjiga je dodana na seznam.",
            rezultat.Sporocilo);
    }

    [TestMethod]
    public void DodajNaSeznam_PrepreciPodvojenoKnjigo()
    {
        Knjiznica.DodajNaSeznam(_uporabnikId, _knjigaId);

        var rezultat = Knjiznica.DodajNaSeznam(
            _uporabnikId, _knjigaId);

        Assert.IsFalse(rezultat.Uspeh);
        Assert.AreEqual(
            "Knjiga je že na seznamu.",
            rezultat.Sporocilo);
    }

    [TestMethod]
    public void DodajNaSeznam_NeObstojecaKnjiga()
    {
        var rezultat = Knjiznica.DodajNaSeznam(
            _uporabnikId, -1);

        Assert.IsFalse(rezultat.Uspeh);
        Assert.AreEqual(
            "Knjiga ne obstaja.",
            rezultat.Sporocilo);
    }

    [TestMethod]
    public void OdstraniIzSeznama_OdstraniKnjigo()
    {
        int seznamId = DodajNaSeznam("zelim_prebrati");

        bool rezultat = Knjiznica.OdstraniIzSeznama(
            _uporabnikId, seznamId);

        Assert.IsTrue(rezultat);

        bool ponovno = Knjiznica.OdstraniIzSeznama(
            _uporabnikId, seznamId);

        Assert.IsFalse(ponovno);
    }

    [TestMethod]
    public void OdstraniIzSeznama_NeOdstraniSeznamaDrugegaUporabnika()
    {
        int seznamId = DodajNaSeznam("zelim_prebrati");
        int drugUporabnikId = DodajUporabnika("stranka");

        bool rezultat = Knjiznica.OdstraniIzSeznama(
            drugUporabnikId, seznamId);

        Assert.IsFalse(rezultat);
    }

    // ----- PODALJŠANJE ROKA IZPOSOJE -----

    [TestMethod]
    public void PodaljsajRok_PodaljsaZa14Dni()
    {
        DateTime prvotniRok = DateTime.Today.AddDays(7);
        int izposojaId = DodajIzposojo(prvotniRok);

        var rezultat = Knjiznica.PodaljsajRok(
            _uporabnikId, izposojaId);

        Assert.IsTrue(rezultat.Uspeh);

        using var povezava = new SqliteConnection(Povezava);
        povezava.Open();

        using var ukaz = new SqliteCommand(
            "SELECT Rok, Podaljsano FROM Izposoja WHERE Id = @i",
            povezava);

        ukaz.Parameters.AddWithValue("@i", izposojaId);

        using var bralnik = ukaz.ExecuteReader();
        Assert.IsTrue(bralnik.Read());

        DateTime novRok = Convert.ToDateTime(bralnik["Rok"]);
        bool podaljsano = Convert.ToBoolean(bralnik["Podaljsano"]);

        Assert.AreEqual(prvotniRok.AddDays(14), novRok);
        Assert.IsTrue(podaljsano);
    }

    [TestMethod]
    public void PodaljsajRok_NeDovoliPodaljsanjaCeJeKnjigaRezervirana()
    {
        int izposojaId = DodajIzposojo(DateTime.Today.AddDays(7));
        int drugUporabnikId = DodajUporabnika("stranka");

        using (var povezava = new SqliteConnection(Povezava))
        {
            povezava.Open();
            using var ukaz = new SqliteCommand(
                "INSERT INTO Rezervacija (UporabnikId, KnjigaId, Status) VALUES (@u, @k, 'aktivna')",
                povezava);
            ukaz.Parameters.AddWithValue("@u", drugUporabnikId);
            ukaz.Parameters.AddWithValue("@k", _knjigaId);
            ukaz.ExecuteNonQuery();
        }

        var rezultat = Knjiznica.PodaljsajRok(_uporabnikId, izposojaId);

        Assert.IsFalse(rezultat.Uspeh);
        Assert.AreEqual(
            "Roka ni mogoče podaljšati, ker je knjigo rezerviral drug uporabnik.",
            rezultat.Sporocilo);
    }

    [TestMethod]
    public void PodaljsajRok_NeDovoliDrugegaPodaljsanja()
    {
        int izposojaId = DodajIzposojo(DateTime.Today.AddDays(7));

        Knjiznica.PodaljsajRok(_uporabnikId, izposojaId);

        var rezultat = Knjiznica.PodaljsajRok(
            _uporabnikId, izposojaId);

        Assert.IsFalse(rezultat.Uspeh);
        Assert.AreEqual(
            "Rok izposoje je bil že podaljšan.",
            rezultat.Sporocilo);
    }

    [TestMethod]
    public void PodaljsajRok_NeDovoliPodaljsanjaPoPotekuRoka()
    {
        int izposojaId = DodajIzposojo(DateTime.Today.AddDays(-2));

        var rezultat = Knjiznica.PodaljsajRok(
            _uporabnikId, izposojaId);

        Assert.IsFalse(rezultat.Uspeh);
        Assert.AreEqual(
            "Rok za vračilo je že potekel.",
            rezultat.Sporocilo);
    }

    [TestMethod]
    public void PodaljsajRok_NeDovoliZakljuceneIzposoje()
    {
        int izposojaId = DodajIzposojo(
            DateTime.Today.AddDays(7),
            DateTime.Today);

        var rezultat = Knjiznica.PodaljsajRok(
            _uporabnikId, izposojaId);

        Assert.IsFalse(rezultat.Uspeh);
        Assert.AreEqual(
            "Izposoja je že zaključena.",
            rezultat.Sporocilo);
    }

    [TestMethod]
    public void PodaljsajRok_NeObstojecaIzposoja()
    {
        var rezultat = Knjiznica.PodaljsajRok(
            _uporabnikId, -1);

        Assert.IsFalse(rezultat.Uspeh);
        Assert.AreEqual(
            "Izposoja ne obstaja.",
            rezultat.Sporocilo);
    }

    // ----- IZPOSOJA KNJIGE -----

    [TestMethod]
    public void IzposodiKnjigo_Uspeh()
    {
        NastaviKosovIzposoja(2);

        var rezultat = Knjiznica.IzposodiKnjigo(
            _uporabnikId, _knjigaId);

        Assert.IsTrue(rezultat.Uspeh);
        Assert.AreEqual(
            "Knjiga je izposojena. Rok vračila je čez 14 dni.",
            rezultat.Sporocilo);

        using var povezava = new SqliteConnection(Povezava);
        povezava.Open();

        using var ukaz = new SqliteCommand(
            "SELECT KosovIzposoja FROM Knjiga WHERE Id = @k",
            povezava);

        ukaz.Parameters.AddWithValue("@k", _knjigaId);

        Assert.AreEqual(1, Convert.ToInt32(ukaz.ExecuteScalar()));

        using var preveriIzposojo = new SqliteCommand(
            @"SELECT COUNT(*) FROM Izposoja
              WHERE UporabnikId = @u AND KnjigaId = @k",
            povezava);

        preveriIzposojo.Parameters.AddWithValue("@u", _uporabnikId);
        preveriIzposojo.Parameters.AddWithValue("@k", _knjigaId);

        Assert.AreEqual(
            1, Convert.ToInt32(preveriIzposojo.ExecuteScalar()));
    }

    [TestMethod]
    public void IzposodiKnjigo_NiNaVoljo()
    {
        NastaviKosovIzposoja(0);

        var rezultat = Knjiznica.IzposodiKnjigo(
            _uporabnikId, _knjigaId);

        Assert.IsFalse(rezultat.Uspeh);
        Assert.AreEqual(
            "Knjiga trenutno ni na voljo za izposojo.",
            rezultat.Sporocilo);
    }

    [TestMethod]
    public void IzposodiKnjigo_KnjigaNeObstaja()
    {
        var rezultat = Knjiznica.IzposodiKnjigo(
            _uporabnikId, -1);

        Assert.IsFalse(rezultat.Uspeh);
        Assert.AreEqual(
            "Knjiga ne obstaja.",
            rezultat.Sporocilo);
    }

    // ----- VRAČILO KNJIGE -----

    [TestMethod]
    public void VrniKnjigo_Uspeh()
    {
        int izposojaId = DodajIzposojo(DateTime.Today.AddDays(7));
        NastaviKosovIzposoja(0);

        var rezultat = Knjiznica.VrniKnjigo(
            _uporabnikId, izposojaId);

        Assert.IsTrue(rezultat.Uspeh);
        Assert.AreEqual(
            "Knjiga je uspešno vrnjena.",
            rezultat.Sporocilo);

        using var povezava = new SqliteConnection(Povezava);
        povezava.Open();

        using var preveriZalogo = new SqliteCommand(
            "SELECT KosovIzposoja FROM Knjiga WHERE Id = @k",
            povezava);

        preveriZalogo.Parameters.AddWithValue("@k", _knjigaId);

        Assert.AreEqual(
            1, Convert.ToInt32(preveriZalogo.ExecuteScalar()));

        using var preveriVrnitev = new SqliteCommand(
            "SELECT DatumVrnitve FROM Izposoja WHERE Id = @i",
            povezava);

        preveriVrnitev.Parameters.AddWithValue("@i", izposojaId);

        Assert.IsNotNull(preveriVrnitev.ExecuteScalar());
    }

    [TestMethod]
    public void VrniKnjigo_NeObstojecaIzposoja()
    {
        var rezultat = Knjiznica.VrniKnjigo(_uporabnikId, -1);

        Assert.IsFalse(rezultat.Uspeh);
        Assert.AreEqual("Izposoja ne obstaja.", rezultat.Sporocilo);
    }

    [TestMethod]
    public void VrniKnjigo_KnjigaJeZeVrnjena()
    {
        int izposojaId = DodajIzposojo(
            DateTime.Today.AddDays(7),
            DateTime.Today);

        var rezultat = Knjiznica.VrniKnjigo(
            _uporabnikId, izposojaId);

        Assert.IsFalse(rezultat.Uspeh);
        Assert.AreEqual("Knjiga je že vrnjena.", rezultat.Sporocilo);
    }

    // ----- REZERVACIJA KNJIGE -----

    [TestMethod]
    public void RezervirajKnjigo_Uspeh()
    {
        NastaviKosovIzposoja(0);

        var rezultat = Knjiznica.RezervirajKnjigo(
            _uporabnikId, _knjigaId);

        Assert.IsTrue(rezultat.Uspeh);
        Assert.AreEqual(
            "Rezervacija knjige je uspešno oddana.",
            rezultat.Sporocilo);
    }

    [TestMethod]
    public void RezervirajKnjigo_KnjigaJeNaVoljo()
    {
        var rezultat = Knjiznica.RezervirajKnjigo(
            _uporabnikId, _knjigaId);

        Assert.IsFalse(rezultat.Uspeh);
        Assert.AreEqual(
            "Knjiga je trenutno na voljo in je ni treba rezervirati.",
            rezultat.Sporocilo);
    }

    [TestMethod]
    public void RezervirajKnjigo_PrepreciPodvojenoRezervacijo()
    {
        NastaviKosovIzposoja(0);

        Knjiznica.RezervirajKnjigo(_uporabnikId, _knjigaId);

        var rezultat = Knjiznica.RezervirajKnjigo(
            _uporabnikId, _knjigaId);

        Assert.IsFalse(rezultat.Uspeh);
        Assert.AreEqual(
            "Za to knjigo že imate aktivno rezervacijo.",
            rezultat.Sporocilo);
    }

    [TestMethod]
    public void RezervirajKnjigo_KnjigaNeObstaja()
    {
        var rezultat = Knjiznica.RezervirajKnjigo(
            _uporabnikId, -1);

        Assert.IsFalse(rezultat.Uspeh);
        Assert.AreEqual(
            "Knjiga ne obstaja.",
            rezultat.Sporocilo);
    }

    [TestMethod]
    public void PregledRezervacij_VrneRezervacijeUporabnika()
    {
        NastaviKosovIzposoja(0);
        Knjiznica.RezervirajKnjigo(_uporabnikId, _knjigaId);

        var rezultat = Knjiznica.PregledRezervacij(_uporabnikId);

        Assert.AreEqual(1, rezultat.Count);
    }

    [TestMethod]
    public void PregledRezervacij_PrazenSeznam()
    {
        var rezultat = Knjiznica.PregledRezervacij(_uporabnikId);

        Assert.AreEqual(0, rezultat.Count);
    }

    // ----- NASTAVITVE OBVESTIL -----

    [TestMethod]
    public void PregledNastavitevObvestil_UstvariPrivzeteNastavitve()
    {
        var rezultat = Knjiznica.PregledNastavitevObvestil(_uporabnikId);

        Assert.IsTrue(Convert.ToBoolean(
            Lastnost(rezultat, "OpomnikRoka")));

        Assert.IsTrue(Convert.ToBoolean(
            Lastnost(rezultat, "Priporocila")));

        Assert.IsTrue(Convert.ToBoolean(
            Lastnost(rezultat, "Rezervacije")));
    }

    [TestMethod]
    public void PregledNastavitevObvestil_VrneObstojeceNastavitve()
    {
        Knjiznica.ShraniNastavitveObvestil(
            _uporabnikId, false, true, false);

        var rezultat = Knjiznica.PregledNastavitevObvestil(_uporabnikId);

        Assert.IsFalse(Convert.ToBoolean(
            Lastnost(rezultat, "OpomnikRoka")));

        Assert.IsTrue(Convert.ToBoolean(
            Lastnost(rezultat, "Priporocila")));

        Assert.IsFalse(Convert.ToBoolean(
            Lastnost(rezultat, "Rezervacije")));
    }

    [TestMethod]
    public void ShraniNastavitveObvestil_ShraniNoveNastavitve()
    {
        var rezultat = Knjiznica.ShraniNastavitveObvestil(
            _uporabnikId, false, true, false);

        Assert.IsTrue(rezultat.Uspeh);
        Assert.AreEqual(
            "Nastavitve obvestil so shranjene.",
            rezultat.Sporocilo);

        var nastavitve =
            Knjiznica.PregledNastavitevObvestil(_uporabnikId);

        Assert.IsFalse(Convert.ToBoolean(
            Lastnost(nastavitve, "OpomnikRoka")));

        Assert.IsTrue(Convert.ToBoolean(
            Lastnost(nastavitve, "Priporocila")));

        Assert.IsFalse(Convert.ToBoolean(
            Lastnost(nastavitve, "Rezervacije")));
    }

    [TestMethod]
    public void ShraniNastavitveObvestil_PosodobiObstojeceNastavitve()
    {
        Knjiznica.ShraniNastavitveObvestil(
            _uporabnikId, true, true, true);

        Knjiznica.ShraniNastavitveObvestil(
            _uporabnikId, false, false, true);

        var rezultat =
            Knjiznica.PregledNastavitevObvestil(_uporabnikId);

        Assert.IsFalse(Convert.ToBoolean(
            Lastnost(rezultat, "OpomnikRoka")));

        Assert.IsFalse(Convert.ToBoolean(
            Lastnost(rezultat, "Priporocila")));

        Assert.IsTrue(Convert.ToBoolean(
            Lastnost(rezultat, "Rezervacije")));
    }

    [TestMethod]
    public void JeObvestiloOmogoceno_PrivzetoVklopljeno()
    {
        Assert.IsTrue(
            Knjiznica.JeObvestiloOmogoceno(_uporabnikId, "rok"));

        Assert.IsTrue(
            Knjiznica.JeObvestiloOmogoceno(_uporabnikId, "priporocila"));

        Assert.IsTrue(
            Knjiznica.JeObvestiloOmogoceno(_uporabnikId, "rezervacije"));
    }

    [TestMethod]
    public void JeObvestiloOmogoceno_VrneShranjeneVrednosti()
    {
        Knjiznica.ShraniNastavitveObvestil(
            _uporabnikId, false, true, false);

        Assert.IsFalse(
            Knjiznica.JeObvestiloOmogoceno(_uporabnikId, "rok"));

        Assert.IsTrue(
            Knjiznica.JeObvestiloOmogoceno(_uporabnikId, "priporocila"));

        Assert.IsFalse(
            Knjiznica.JeObvestiloOmogoceno(_uporabnikId, "rezervacije"));
    }

    [TestMethod]
    public void JeObvestiloOmogoceno_NeveljavnaVrsta()
    {
        bool rezultat = Knjiznica.JeObvestiloOmogoceno(
            _uporabnikId, "napacna_vrsta");

        Assert.IsFalse(rezultat);
    }

    // ----- KONTAKTNI PODATKI -----

[TestMethod]
public void PregledKontaktov_VrnePodatkePodjetjaInZaposlene()
{
    int zaposleniId = DodajUporabnika("administrator");

    var rezultat = Knjiznica.PregledKontaktov();

    Assert.IsNotNull(Lastnost(rezultat, "Podjetje"));

    var zaposleni = Lastnost(rezultat, "Zaposleni");

    Assert.IsNotNull(zaposleni);
    Assert.AreEqual(1, ((List<object>)zaposleni!).Count);
}

[TestMethod]
public void PregledKontaktov_BrezZaposlenih()
{
    using var povezava = new SqliteConnection(Povezava);
    povezava.Open();

    using var ukaz = new SqliteCommand(
        "DELETE FROM Uporabnik WHERE Vloga IN ('zaposleni', 'administrator')",
        povezava);

    ukaz.ExecuteNonQuery();

    var rezultat = Knjiznica.PregledKontaktov();

    var zaposleni = Lastnost(rezultat, "Zaposleni");

    Assert.IsNotNull(zaposleni);
    Assert.AreEqual(0, ((List<object>)zaposleni!).Count);
}

    // ----- PRIPOROČILA KNJIG -----

    [TestMethod]
    public void PriporocilaKnjig_VrneKnjigeZEnakimZanrom()
    {
        string zanr = $"UnikatniZanr_{Guid.NewGuid():N}";

        using (var povezava = new SqliteConnection(Povezava))
        {
            povezava.Open();
            using var ukaz = new SqliteCommand(
                "UPDATE Knjiga SET Zanr = @z WHERE Id = @id", povezava);
            ukaz.Parameters.AddWithValue("@z", zanr);
            ukaz.Parameters.AddWithValue("@id", _knjigaId);
            ukaz.ExecuteNonQuery();
        }

        DodajNaSeznam("prebrano");

        DodajKnjigo("Druga knjiga istega žanra", zanr);
        DodajKnjigo("Knjiga drugega žanra", "Kriminalka");

        var rezultat = Knjiznica.PriporocilaKnjig(_uporabnikId);

        Assert.AreEqual(1, rezultat.Count);
        Assert.AreEqual(
            "Druga knjiga istega žanra",
            Lastnost(rezultat[0], "Naslov"));
    }

    [TestMethod]
    public void PriporocilaKnjig_PrazenSeznamPrebranihKnjig()
    {
        var rezultat = Knjiznica.PriporocilaKnjig(_uporabnikId);

        Assert.AreEqual(0, rezultat.Count);
    }

    [TestMethod]
    public void PriporocilaKnjig_NeVrneKnjigKiSoZeNaSeznamu()
    {
        string zanr = $"UnikatniZanr_{Guid.NewGuid():N}";

        using (var povezava = new SqliteConnection(Povezava))
        {
            povezava.Open();
            using var ukaz = new SqliteCommand(
                "UPDATE Knjiga SET Zanr = @z WHERE Id = @id", povezava);
            ukaz.Parameters.AddWithValue("@z", zanr);
            ukaz.Parameters.AddWithValue("@id", _knjigaId);
            ukaz.ExecuteNonQuery();
        }

        DodajNaSeznam("prebrano");

        int knjigaId = DodajKnjigo(
            "Knjiga na seznamu", zanr);

        DodajNaSeznam(knjigaId, "zelim_prebrati");

        var rezultat = Knjiznica.PriporocilaKnjig(_uporabnikId);

        Assert.AreEqual(0, rezultat.Count);
    }

    [TestMethod]
    public void PriporocilaKnjig_IzklopljenaPriporocila()
    {
        DodajNaSeznam("prebrano");

        DodajKnjigo("Druga fantazijska knjiga", "Fantazija");

        Knjiznica.ShraniNastavitveObvestil(
            _uporabnikId, true, false, true);

        var rezultat = Knjiznica.PriporocilaKnjig(_uporabnikId);

        Assert.AreEqual(0, rezultat.Count);
    }

    // ----- NALAGANJE SVOJIH KNJIG -----

    [TestMethod]
    public void OddajSvojoKnjigo_Uspeh()
    {
        var rezultat = Knjiznica.OddajSvojoKnjigo(
            _uporabnikId,
            "Moja knjiga",
            "Moj avtor",
            "Fantazija",
            2024,
            "Opis moje knjige",
            null,
            null);

        Assert.IsTrue(rezultat.Item1);
        Assert.AreEqual(
            "Ponudba knjige je bila uspešno oddana.",
            rezultat.Item2);

        using var povezava = new SqliteConnection(Povezava);
        povezava.Open();

        using var ukaz = new SqliteCommand(@"
            SELECT COUNT(*) FROM OdkupKnjige
            WHERE UporabnikId = @u
              AND Naslov = 'Moja knjiga'
              AND Avtor = 'Moj avtor'
              AND Status = 'oddana'
        ", povezava);

        ukaz.Parameters.AddWithValue("@u", _uporabnikId);

        Assert.AreEqual(1, Convert.ToInt32(ukaz.ExecuteScalar()));
    }

    [TestMethod]
    public void OddajSvojoKnjigo_NeDovoliPraznegaNaslova()
    {
        var rezultat = Knjiznica.OddajSvojoKnjigo(
            _uporabnikId,
            "",
            "Moj avtor",
            "Fantazija",
            2024,
            "Opis",
            null,
            null);

        Assert.IsFalse(rezultat.Item1);
        Assert.AreEqual(
            "Naslov in avtor knjige sta obvezna.",
            rezultat.Item2);
    }

    [TestMethod]
    public void OddajSvojoKnjigo_NeDovoliPraznegaAvtorja()
    {
        var rezultat = Knjiznica.OddajSvojoKnjigo(
            _uporabnikId,
            "Moja knjiga",
            "",
            "Fantazija",
            2024,
            "Opis",
            null,
            null);

        Assert.IsFalse(rezultat.Item1);
        Assert.AreEqual(
            "Naslov in avtor knjige sta obvezna.",
            rezultat.Item2);
    }

    [TestMethod]
    public void OddajSvojoKnjigo_NeDovoliNedovoljeneKoncniceFotografije()
    {
        var rezultat = Knjiznica.OddajSvojoKnjigo(
            _uporabnikId,
            "Moja knjiga",
            "Moj avtor",
            "Fantazija",
            2024,
            "Opis",
            new byte[] { 1, 2, 3 },
            "slika.gif");

        Assert.IsFalse(rezultat.Item1);
        Assert.AreEqual(
            "Fotografija mora biti v formatu JPG, JPEG, PNG ali WEBP.",
            rezultat.Item2);
    }

    [TestMethod]
    public void OddajSvojoKnjigo_ShraniFotografijo()
    {
        var rezultat = Knjiznica.OddajSvojoKnjigo(
            _uporabnikId,
            "Moja knjiga s sliko",
            "Moj avtor",
            "Fantazija",
            2024,
            "Opis",
            new byte[] { 1, 2, 3 },
            "slika.jpg");

        Assert.IsTrue(rezultat.Item1);

        using var povezava = new SqliteConnection(Povezava);
        povezava.Open();

        using var ukaz = new SqliteCommand(@"
            SELECT Slika FROM OdkupKnjige
            WHERE UporabnikId = @u
              AND Naslov = 'Moja knjiga s sliko'
        ", povezava);

        ukaz.Parameters.AddWithValue("@u", _uporabnikId);

        string? potSlike = Convert.ToString(ukaz.ExecuteScalar());

        Assert.IsNotNull(potSlike);
        Assert.IsTrue(potSlike!.EndsWith(".jpg"));

        string potDatoteke = Path.Combine(
            Directory.GetCurrentDirectory(),
            "wwwroot",
            potSlike.TrimStart('/').Replace(
                '/', Path.DirectorySeparatorChar));

        Assert.IsTrue(File.Exists(potDatoteke));
    }

    // ----- PREGLED ODDANIH KNJIG -----

    [TestMethod]
    public void PregledOddanihKnjig_VrneOddaneKnjigeUporabnika()
    {
        Knjiznica.OddajSvojoKnjigo(
            _uporabnikId,
            "Prva oddana knjiga",
            "Prvi avtor",
            "Fantazija",
            2024,
            "Opis prve knjige",
            null,
            null);

        Knjiznica.OddajSvojoKnjigo(
            _uporabnikId,
            "Druga oddana knjiga",
            "Drugi avtor",
            "Kriminalka",
            2023,
            "Opis druge knjige",
            null,
            null);

        var rezultat = Knjiznica.PregledOddanihKnjig(_uporabnikId);

        Assert.AreEqual(2, rezultat.Count);
    }

    [TestMethod]
    public void PregledOddanihKnjig_PrazenSeznam()
    {
        var rezultat = Knjiznica.PregledOddanihKnjig(_uporabnikId);

        Assert.AreEqual(0, rezultat.Count);
    }

    [TestMethod]
    public void PregledOddanihKnjig_VrneStatusOddaneKnjige()
    {
        Knjiznica.OddajSvojoKnjigo(
            _uporabnikId,
            "Oddana knjiga",
            "Testni avtor",
            "Fantazija",
            2024,
            "Opis knjige",
            null,
            null);

        var rezultat = Knjiznica.PregledOddanihKnjig(_uporabnikId);

        Assert.AreEqual(1, rezultat.Count);
        Assert.AreEqual(
            "oddana",
            Lastnost(rezultat[0], "Status"));
    }

    // ----- SEZNAM PREBRANIH KNJIG -----

    [TestMethod]
    public void DodajNaPrebrane_DodaKnjigo()
    {
        var rezultat = Knjiznica.DodajNaPrebrane(_uporabnikId, _knjigaId);
        Assert.IsTrue(rezultat.Uspeh);
        Assert.AreEqual(1, Knjiznica.PregledPrebranih(_uporabnikId).Count);
    }

    [TestMethod]
    public void DodajNaPrebrane_PrepreciPodvojenoKnjigo()
    {
        Knjiznica.DodajNaPrebrane(_uporabnikId, _knjigaId);
        var rezultat = Knjiznica.DodajNaPrebrane(_uporabnikId, _knjigaId);
        Assert.IsFalse(rezultat.Uspeh);
    }

    [TestMethod]
    public void OdstraniIzPrebranih_OdstraniSamoLastnoKnjigo()
    {
        Knjiznica.DodajNaPrebrane(_uporabnikId, _knjigaId);
        var seznam = Knjiznica.PregledPrebranih(_uporabnikId);
        int seznamId = Convert.ToInt32(Lastnost(seznam[0], "SeznamId"));

        Assert.IsTrue(Knjiznica.OdstraniIzPrebranih(_uporabnikId, seznamId));
        Assert.AreEqual(0, Knjiznica.PregledPrebranih(_uporabnikId).Count);
    }

}
