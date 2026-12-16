using System.Text.Json;

namespace DockerNaloga.Tests;

// Testi za razred Ocene (UZ17 ocenjevanje, UZ18 komentiranje, UZ19 urejanje in brisanje komentarjev).
// Testi tečejo vzporedno na skupni bazi, zato si vsak test ustvari svojega uporabnika in svojo knjigo.
[TestClass]
public class OceneTests
{
    private static int NovUporabnik()
    {
        var email = $"{Guid.NewGuid():N}@test.si";
        var rezultat = Uporabnik.Registracija("Test", "Uporabnik", email, "Geslo1234!");
        Assert.IsTrue(rezultat.Uspeh, rezultat.Sporocilo);
        return Uporabnik.NajdiPoEmailu(email)!.Id;
    }

    private static int NovaKnjiga()
    {
        var zaposleni = NovUporabnik();
        var rezultat = Kosarica.DodajKnjigo(zaposleni, "Testna knjiga", "Avtor", null, null, null, 10m, null, 1, 1);
        Assert.IsTrue(rezultat.uspeh, rezultat.sporocilo);
        return rezultat.knjigaId!.Value;
    }

    private static string Json(object? o) => JsonSerializer.Serialize(o);

    // ----- Oceni, PovprecnaOcena -----
    [TestMethod]
    public void Test_Oceni_OcenaEnaInPet()
    {
        var knjiga = NovaKnjiga();
        Assert.IsTrue(Ocene.Oceni(NovUporabnik(), knjiga, 1).uspeh);
        Assert.IsTrue(Ocene.Oceni(NovUporabnik(), knjiga, 5).uspeh);

        var (povprecje, stevilo) = Ocene.PovprecnaOcena(knjiga);
        Assert.AreEqual(2, stevilo);
        Assert.AreEqual(3.0, povprecje, 0.001);
    }

    [TestMethod]
    public void Test_Oceni_NeveljavnaOcena()
    {
        var uporabnik = NovUporabnik();
        var knjiga = NovaKnjiga();

        var nic = Ocene.Oceni(uporabnik, knjiga, 0);
        Assert.IsFalse(nic.uspeh);
        Assert.AreEqual("Ocena mora biti od 1 do 5.", nic.sporocilo);

        var sest = Ocene.Oceni(uporabnik, knjiga, 6);
        Assert.IsFalse(sest.uspeh);

        Assert.AreEqual(0, Ocene.PovprecnaOcena(knjiga).stevilo);
    }

    [TestMethod]
    public void Test_Oceni_PonovnaOcenaPosodobiStaro()
    {
        var uporabnik = NovUporabnik();
        var knjiga = NovaKnjiga();
        Assert.IsTrue(Ocene.Oceni(uporabnik, knjiga, 2).uspeh);
        Assert.IsTrue(Ocene.Oceni(uporabnik, knjiga, 5).uspeh);

        var (povprecje, stevilo) = Ocene.PovprecnaOcena(knjiga);
        Assert.AreEqual(1, stevilo);
        Assert.AreEqual(5.0, povprecje, 0.001);
    }

    [TestMethod]
    public void Test_Oceni_KnjigaNeObstaja()
    {
        var r = Ocene.Oceni(NovUporabnik(), int.MaxValue, 4);
        Assert.IsFalse(r.uspeh);
        Assert.AreEqual("Knjiga ne obstaja.", r.sporocilo);
    }

    [TestMethod]
    public void Test_PovprecnaOcena_BrezOcen()
    {
        var (povprecje, stevilo) = Ocene.PovprecnaOcena(NovaKnjiga());
        Assert.AreEqual(0, stevilo);
        Assert.AreEqual(0.0, povprecje, 0.001);
    }

    [TestMethod]
    public void Test_PovprecnaOcena_VecOcen()
    {
        var knjiga = NovaKnjiga();
        Ocene.Oceni(NovUporabnik(), knjiga, 3);
        Ocene.Oceni(NovUporabnik(), knjiga, 4);
        Ocene.Oceni(NovUporabnik(), knjiga, 5);

        var (povprecje, stevilo) = Ocene.PovprecnaOcena(knjiga);
        Assert.AreEqual(3, stevilo);
        Assert.AreEqual(4.0, povprecje, 0.001);
    }

    [TestMethod]
    public void Test_KnjigaObstaja()
    {
        Assert.IsTrue(Ocene.KnjigaObstaja(NovaKnjiga()));
        Assert.IsFalse(Ocene.KnjigaObstaja(int.MaxValue));
    }

    // ----- DodajKomentar -----
    [TestMethod]
    public void Test_DodajKomentar_Uspeh()
    {
        var knjiga = NovaKnjiga();
        var r = Ocene.DodajKomentar(NovUporabnik(), knjiga, "Zelo dobra knjiga.");
        Assert.IsTrue(r.uspeh);
        Assert.IsNotNull(r.komentarId);
        Assert.AreEqual(1, Ocene.PregledKomentarjev(knjiga)!.Count);
    }

    [TestMethod]
    public void Test_DodajKomentar_PrazenKomentar()
    {
        var r = Ocene.DodajKomentar(NovUporabnik(), NovaKnjiga(), "   ");
        Assert.IsFalse(r.uspeh);
        Assert.AreEqual("Komentar ne sme biti prazen.", r.sporocilo);
        Assert.IsNull(r.komentarId);
    }

    [TestMethod]
    public void Test_DodajKomentar_MejaPetsto()
    {
        var uporabnik = NovUporabnik();
        var knjiga = NovaKnjiga();

        Assert.IsTrue(Ocene.DodajKomentar(uporabnik, knjiga, new string('a', 500)).uspeh);

        var predolg = Ocene.DodajKomentar(uporabnik, knjiga, new string('a', 501));
        Assert.IsFalse(predolg.uspeh);
        Assert.IsTrue(predolg.sporocilo.Contains("predolg"));
    }

    [TestMethod]
    public void Test_DodajKomentar_KnjigaNeObstaja()
    {
        var r = Ocene.DodajKomentar(NovUporabnik(), int.MaxValue, "Test");
        Assert.IsFalse(r.uspeh);
        Assert.AreEqual("Knjiga ne obstaja.", r.sporocilo);
    }

    // ----- PregledKomentarjev -----
    [TestMethod]
    public void Test_PregledKomentarjev_NajnovejsiPrvi()
    {
        var uporabnik = NovUporabnik();
        var knjiga = NovaKnjiga();
        Ocene.DodajKomentar(uporabnik, knjiga, "Prvi komentar");
        Ocene.DodajKomentar(uporabnik, knjiga, "Drugi komentar");

        var seznam = Ocene.PregledKomentarjev(knjiga)!;
        Assert.AreEqual(2, seznam.Count);

        var json = Json(seznam);
        Assert.IsTrue(json.IndexOf("Drugi komentar") < json.IndexOf("Prvi komentar"));
    }

    [TestMethod]
    public void Test_PregledKomentarjev_KnjigaNeObstaja()
    {
        Assert.IsNull(Ocene.PregledKomentarjev(int.MaxValue));
    }

    // ----- UrediKomentar -----
    [TestMethod]
    public void Test_UrediKomentar_LastenKomentar()
    {
        var uporabnik = NovUporabnik();
        var knjiga = NovaKnjiga();
        var id = Ocene.DodajKomentar(uporabnik, knjiga, "Staro besedilo").komentarId!.Value;

        var r = Ocene.UrediKomentar(uporabnik, id, "Novo besedilo");
        Assert.AreEqual(200, r.koda);

        var json = Json(Ocene.PregledKomentarjev(knjiga));
        Assert.IsTrue(json.Contains("Novo besedilo"));
        Assert.IsFalse(json.Contains("Staro besedilo"));
    }

    [TestMethod]
    public void Test_UrediKomentar_TujKomentar()
    {
        var knjiga = NovaKnjiga();
        var id = Ocene.DodajKomentar(NovUporabnik(), knjiga, "Komentar prvega").komentarId!.Value;

        var r = Ocene.UrediKomentar(NovUporabnik(), id, "Poskus popravka");
        Assert.AreEqual(403, r.koda);
        Assert.IsTrue(Json(Ocene.PregledKomentarjev(knjiga)).Contains("Komentar prvega"));
    }

    [TestMethod]
    public void Test_UrediKomentar_PraznoBesedilo()
    {
        var uporabnik = NovUporabnik();
        var id = Ocene.DodajKomentar(uporabnik, NovaKnjiga(), "Besedilo").komentarId!.Value;

        var r = Ocene.UrediKomentar(uporabnik, id, "");
        Assert.AreEqual(400, r.koda);
    }

    [TestMethod]
    public void Test_UrediKomentar_NeObstaja()
    {
        var r = Ocene.UrediKomentar(NovUporabnik(), int.MaxValue, "Besedilo");
        Assert.AreEqual(404, r.koda);
        Assert.AreEqual("Komentar ne obstaja.", r.sporocilo);
    }

    // ----- IzbrisiKomentar -----
    [TestMethod]
    public void Test_IzbrisiKomentar_Lasten()
    {
        var uporabnik = NovUporabnik();
        var knjiga = NovaKnjiga();
        var id = Ocene.DodajKomentar(uporabnik, knjiga, "Za brisanje").komentarId!.Value;

        Assert.AreEqual(200, Ocene.IzbrisiKomentar(uporabnik, id, false).koda);
        Assert.AreEqual(0, Ocene.PregledKomentarjev(knjiga)!.Count);
    }

    [TestMethod]
    public void Test_IzbrisiKomentar_TujKotNavadenUporabnik()
    {
        var knjiga = NovaKnjiga();
        var id = Ocene.DodajKomentar(NovUporabnik(), knjiga, "Tuj komentar").komentarId!.Value;

        Assert.AreEqual(403, Ocene.IzbrisiKomentar(NovUporabnik(), id, false).koda);
        Assert.AreEqual(1, Ocene.PregledKomentarjev(knjiga)!.Count);
    }

    [TestMethod]
    public void Test_IzbrisiKomentar_TujKotZaposleni()
    {
        var knjiga = NovaKnjiga();
        var id = Ocene.DodajKomentar(NovUporabnik(), knjiga, "Neprimeren komentar").komentarId!.Value;

        Assert.AreEqual(200, Ocene.IzbrisiKomentar(NovUporabnik(), id, true).koda);
        Assert.AreEqual(0, Ocene.PregledKomentarjev(knjiga)!.Count);
    }

    [TestMethod]
    public void Test_IzbrisiKomentar_NeObstaja()
    {
        var r = Ocene.IzbrisiKomentar(NovUporabnik(), int.MaxValue, false);
        Assert.AreEqual(404, r.koda);
    }
}
