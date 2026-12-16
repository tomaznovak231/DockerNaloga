using System.Text.Json;

namespace DockerNaloga.Tests;

// Testi za razred Katalog (UZ14 filtriranje, UZ15 razvrščanje).
// Testi tečejo vzporedno na skupni bazi. Vsak test zato uporabi svoj naključni žanr in filtrira po njem,
// tako da vidi samo knjige, ki jih je sam ustvaril.
[TestClass]
public class KatalogTests
{
    private static int NovUporabnik()
    {
        var email = $"{Guid.NewGuid():N}@test.si";
        var rezultat = Uporabnik.Registracija("Test", "Uporabnik", email, "Geslo1234!");
        Assert.IsTrue(rezultat.Uspeh, rezultat.Sporocilo);
        return Uporabnik.NajdiPoEmailu(email)!.Id;
    }

    private static string NovZanr() => "Zanr" + Guid.NewGuid().ToString("N");

    private static int NovaKnjiga(int uid, string zanr, decimal cena, int kosovNakup = 1, int kosovIzposoja = 0,
        string naslov = "Testna knjiga", int leto = 2020)
    {
        var rezultat = Kosarica.DodajKnjigo(uid, naslov, "Avtor", zanr, leto, null, cena, null, kosovNakup, kosovIzposoja);
        Assert.IsTrue(rezultat.uspeh, rezultat.sporocilo);
        return rezultat.knjigaId!.Value;
    }

    // Prebere naslove iz rezultata (anonimnih objektov ne moremo brati neposredno, zato prek JSON).
    private static string Naslovi(List<object>? knjige)
    {
        using var doc = JsonDocument.Parse(JsonSerializer.Serialize(knjige));
        return string.Join(",", doc.RootElement.EnumerateArray().Select(e => e.GetProperty("Naslov").GetString()));
    }

    // ----- Filtriranje -----
    [TestMethod]
    public void Test_Poisci_PoZanru()
    {
        var uporabnik = NovUporabnik();
        var zanr = NovZanr();
        NovaKnjiga(uporabnik, zanr, 10m);
        NovaKnjiga(uporabnik, zanr, 12m);
        NovaKnjiga(uporabnik, NovZanr(), 10m);

        var r = Katalog.Poisci(null, zanr, null, null, false, null, null);
        Assert.IsTrue(r.uspeh);
        Assert.AreEqual(2, r.knjige!.Count);
        Assert.AreEqual("", r.sporocilo);
    }

    [TestMethod]
    public void Test_Poisci_PoCeni()
    {
        var uporabnik = NovUporabnik();
        var zanr = NovZanr();
        NovaKnjiga(uporabnik, zanr, 5m);
        NovaKnjiga(uporabnik, zanr, 15m);
        NovaKnjiga(uporabnik, zanr, 25m);

        Assert.AreEqual(1, Katalog.Poisci(null, zanr, 10m, 20m, false, null, null).knjige!.Count);
        Assert.AreEqual(2, Katalog.Poisci(null, zanr, 10m, null, false, null, null).knjige!.Count);
        Assert.AreEqual(2, Katalog.Poisci(null, zanr, null, 20m, false, null, null).knjige!.Count);
        Assert.AreEqual(1, Katalog.Poisci(null, zanr, 15m, 15m, false, null, null).knjige!.Count);
    }

    [TestMethod]
    public void Test_Poisci_NaZalogi()
    {
        var uporabnik = NovUporabnik();
        var zanr = NovZanr();
        NovaKnjiga(uporabnik, zanr, 10m, kosovNakup: 1, kosovIzposoja: 0);
        NovaKnjiga(uporabnik, zanr, 10m, kosovNakup: 0, kosovIzposoja: 1);
        NovaKnjiga(uporabnik, zanr, 10m, kosovNakup: 0, kosovIzposoja: 0);

        Assert.AreEqual(2, Katalog.Poisci(null, zanr, null, null, true, null, null).knjige!.Count);
        Assert.AreEqual(3, Katalog.Poisci(null, zanr, null, null, false, null, null).knjige!.Count);
    }

    [TestMethod]
    public void Test_Poisci_KombinacijaFiltrov()
    {
        var uporabnik = NovUporabnik();
        var zanr = NovZanr();
        NovaKnjiga(uporabnik, zanr, 5m, kosovNakup: 1);
        NovaKnjiga(uporabnik, zanr, 15m, kosovNakup: 1);
        NovaKnjiga(uporabnik, zanr, 15m, kosovNakup: 0, kosovIzposoja: 0);
        NovaKnjiga(uporabnik, NovZanr(), 15m, kosovNakup: 1);

        var r = Katalog.Poisci(null, zanr, 10m, 20m, true, null, null);
        Assert.IsTrue(r.uspeh);
        Assert.AreEqual(1, r.knjige!.Count);
    }

    [TestMethod]
    public void Test_Poisci_BrezZadetkov()
    {
        var r = Katalog.Poisci(null, NovZanr(), null, null, false, null, null);
        Assert.IsTrue(r.uspeh);
        Assert.AreEqual(0, r.knjige!.Count);
        Assert.AreEqual("Ni zadetkov za izbrane filtre.", r.sporocilo);
    }

    [TestMethod]
    public void Test_Poisci_IskalniNiz()
    {
        var uporabnik = NovUporabnik();
        var zanr = NovZanr();
        var zeton = "Zeton" + Guid.NewGuid().ToString("N");
        NovaKnjiga(uporabnik, zanr, 10m, naslov: "Knjiga " + zeton);
        NovaKnjiga(uporabnik, zanr, 10m, naslov: "Druga knjiga");

        var r = Katalog.Poisci(zeton.ToLower(), zanr, null, null, false, null, null);
        Assert.AreEqual(1, r.knjige!.Count);
    }

    [TestMethod]
    public void Test_Poisci_NeveljavnaCena()
    {
        var napacenRazpon = Katalog.Poisci(null, null, 20m, 10m, false, null, null);
        Assert.IsFalse(napacenRazpon.uspeh);
        Assert.IsTrue(napacenRazpon.sporocilo.Contains("Najmanjša"));
        Assert.IsNull(napacenRazpon.knjige);

        var negativna = Katalog.Poisci(null, null, -1m, null, false, null, null);
        Assert.IsFalse(negativna.uspeh);
        Assert.AreEqual("Cena ne sme biti negativna.", negativna.sporocilo);
    }

    // ----- Razvrščanje -----
    [TestMethod]
    public void Test_Poisci_RazvrstiPoCeni()
    {
        var uporabnik = NovUporabnik();
        var zanr = NovZanr();
        NovaKnjiga(uporabnik, zanr, 30m, naslov: "Tri");
        NovaKnjiga(uporabnik, zanr, 10m, naslov: "Ena");
        NovaKnjiga(uporabnik, zanr, 20m, naslov: "Dve");

        var narascajoce = Katalog.Poisci(null, zanr, null, null, false, "cena", "narascajoce");
        Assert.AreEqual("Ena,Dve,Tri", Naslovi(narascajoce.knjige));

        var padajoce = Katalog.Poisci(null, zanr, null, null, false, "cena", "padajoce");
        Assert.AreEqual("Tri,Dve,Ena", Naslovi(padajoce.knjige));
    }

    [TestMethod]
    public void Test_Poisci_RazvrstiPoNaslovu()
    {
        var uporabnik = NovUporabnik();
        var zanr = NovZanr();
        NovaKnjiga(uporabnik, zanr, 10m, naslov: "Banana");
        NovaKnjiga(uporabnik, zanr, 10m, naslov: "cesta");
        NovaKnjiga(uporabnik, zanr, 10m, naslov: "Avto");

        // privzeto razvrščanje je po naslovu naraščajoče, velike in male črke se ne razlikujejo
        Assert.AreEqual("Avto,Banana,cesta", Naslovi(Katalog.Poisci(null, zanr, null, null, false, null, null).knjige));
        Assert.AreEqual("cesta,Banana,Avto",
            Naslovi(Katalog.Poisci(null, zanr, null, null, false, "naslov", "padajoce").knjige));
    }

    [TestMethod]
    public void Test_Poisci_RazvrstiPoOceni()
    {
        var uporabnik = NovUporabnik();
        var zanr = NovZanr();
        var slaba = NovaKnjiga(uporabnik, zanr, 10m, naslov: "Slaba");
        var dobra = NovaKnjiga(uporabnik, zanr, 10m, naslov: "Dobra");
        var povprecna = NovaKnjiga(uporabnik, zanr, 10m, naslov: "Povprecna");
        Assert.IsTrue(Ocene.Oceni(uporabnik, slaba, 1).uspeh);
        Assert.IsTrue(Ocene.Oceni(uporabnik, dobra, 5).uspeh);
        Assert.IsTrue(Ocene.Oceni(uporabnik, povprecna, 3).uspeh);

        var padajoce = Katalog.Poisci(null, zanr, null, null, false, "ocena", "padajoce");
        Assert.AreEqual("Dobra,Povprecna,Slaba", Naslovi(padajoce.knjige));

        var narascajoce = Katalog.Poisci(null, zanr, null, null, false, "ocena", "narascajoce");
        Assert.AreEqual("Slaba,Povprecna,Dobra", Naslovi(narascajoce.knjige));
    }

    [TestMethod]
    public void Test_Poisci_RazvrstiPoLetu()
    {
        var uporabnik = NovUporabnik();
        var zanr = NovZanr();
        NovaKnjiga(uporabnik, zanr, 10m, naslov: "B", leto: 2010);
        NovaKnjiga(uporabnik, zanr, 10m, naslov: "A", leto: 1990);
        NovaKnjiga(uporabnik, zanr, 10m, naslov: "C", leto: 2000);

        Assert.AreEqual("A,C,B", Naslovi(Katalog.Poisci(null, zanr, null, null, false, "leto", null).knjige));
    }

    [TestMethod]
    public void Test_Poisci_NeveljavenKriterij()
    {
        var r = Katalog.Poisci(null, null, null, null, false, "barva", null);
        Assert.IsFalse(r.uspeh);
        Assert.IsTrue(r.sporocilo.Contains("naslov, cena, ocena, leto"));
        Assert.IsNull(r.knjige);
    }

    [TestMethod]
    public void Test_Poisci_NeveljavnaSmer()
    {
        var r = Katalog.Poisci(null, null, null, null, false, "cena", "navzgor");
        Assert.IsFalse(r.uspeh);
        Assert.IsTrue(r.sporocilo.Contains("narascajoce"));
    }
}
