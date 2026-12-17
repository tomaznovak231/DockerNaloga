using System.Text.Json;

namespace DockerNaloga.Tests;

// Testi za razred Gradiva (UZ16). Vsak test si ustvari svojega uporabnika, zato so med seboj neodvisni.
[TestClass]
public class GradivaTests
{
    private static int NovUporabnik()
    {
        var email = $"{Guid.NewGuid():N}@test.si";
        var rezultat = Uporabnik.Registracija("Test", "Uporabnik", email, "Geslo1234!");
        Assert.IsTrue(rezultat.Uspeh, rezultat.Sporocilo);
        return Uporabnik.NajdiPoEmailu(email)!.Id;
    }

    private static byte[] Vsebina(int dolzina = 100) => Enumerable.Range(0, dolzina).Select(i => (byte)(i % 251)).ToArray();

    // ----- Preveri (pogoji iz zgodbe) -----
    [TestMethod]
    public void Test_Preveri_PdfDo50MB()
    {
        Assert.IsNull(Gradiva.Preveri("skripta.pdf", 1024));
        Assert.IsNull(Gradiva.Preveri("SKRIPTA.PDF", 1024));
        Assert.IsNull(Gradiva.Preveri("skripta.pdf", Gradiva.NajvecBajtov));
    }

    [TestMethod]
    public void Test_Preveri_ExeJeZavrnjen()
    {
        var napaka = Gradiva.Preveri("program.exe", 1024);
        Assert.IsNotNull(napaka);
        Assert.IsTrue(napaka!.Contains("ni dovoljena"));
    }

    [TestMethod]
    public void Test_Preveri_NadPetdesetMB()
    {
        var napaka = Gradiva.Preveri("skripta.pdf", Gradiva.NajvecBajtov + 1);
        Assert.AreEqual("Datoteka je večja od 50 MB.", napaka);
    }

    [TestMethod]
    public void Test_Preveri_NeveljavnoImeInVelikost()
    {
        Assert.AreEqual("Ime datoteke manjka.", Gradiva.Preveri("  ", 10));
        Assert.AreEqual("Ime datoteke manjka.", Gradiva.Preveri(null, 10));
        Assert.IsNotNull(Gradiva.Preveri("brez-koncnice", 10));
        Assert.AreEqual("Datoteka je prazna.", Gradiva.Preveri("skripta.pdf", 0));
    }

    // ----- Shrani, Pregled, Najdi, Izbrisi -----
    [TestMethod]
    public void Test_Shrani_Uspeh()
    {
        var uporabnik = NovUporabnik();
        var r = Gradiva.Shrani(uporabnik, "skripta.pdf", Vsebina());
        Assert.IsTrue(r.uspeh);
        Assert.IsNotNull(r.gradivoId);

        var json = JsonSerializer.Serialize(Gradiva.Pregled(uporabnik));
        Assert.IsTrue(json.Contains("skripta.pdf"));
        Assert.AreEqual(1, Gradiva.Pregled(uporabnik).Count);
    }

    [TestMethod]
    public void Test_Shrani_ZavrneExe()
    {
        var uporabnik = NovUporabnik();
        var r = Gradiva.Shrani(uporabnik, "virus.exe", Vsebina());
        Assert.IsFalse(r.uspeh);
        Assert.IsNull(r.gradivoId);
        Assert.AreEqual(0, Gradiva.Pregled(uporabnik).Count);
    }

    [TestMethod]
    public void Test_Shrani_OdstraniPotIzImena()
    {
        var uporabnik = NovUporabnik();
        var id = Gradiva.Shrani(uporabnik, "mapa/podmapa/zapiski.txt", Vsebina()).gradivoId!.Value;

        var gradivo = Gradiva.Najdi(uporabnik, id);
        Assert.IsNotNull(gradivo);
        Assert.AreEqual("zapiski.txt", gradivo!.Value.ime);
    }

    [TestMethod]
    public void Test_Najdi_VrnePravoVsebino()
    {
        var uporabnik = NovUporabnik();
        var vsebina = Vsebina(1000);
        var id = Gradiva.Shrani(uporabnik, "skripta.pdf", vsebina).gradivoId!.Value;

        var gradivo = Gradiva.Najdi(uporabnik, id);
        Assert.IsNotNull(gradivo);
        Assert.IsTrue(vsebina.SequenceEqual(gradivo!.Value.vsebina));
    }

    [TestMethod]
    public void Test_Najdi_TujeGradivo()
    {
        var lastnik = NovUporabnik();
        var id = Gradiva.Shrani(lastnik, "skripta.pdf", Vsebina()).gradivoId!.Value;

        Assert.IsNull(Gradiva.Najdi(NovUporabnik(), id));
        Assert.IsNull(Gradiva.Najdi(lastnik, int.MaxValue));
    }

    [TestMethod]
    public void Test_Pregled_VidiSamoSvojaGradiva()
    {
        var prvi = NovUporabnik();
        var drugi = NovUporabnik();
        Gradiva.Shrani(prvi, "prvo.pdf", Vsebina());
        Gradiva.Shrani(prvi, "drugo.pdf", Vsebina());
        Gradiva.Shrani(drugi, "tuje.pdf", Vsebina());

        Assert.AreEqual(2, Gradiva.Pregled(prvi).Count);
        Assert.AreEqual(1, Gradiva.Pregled(drugi).Count);
        Assert.AreEqual(0, Gradiva.Pregled(NovUporabnik()).Count);
    }

    [TestMethod]
    public void Test_Izbrisi_LastnoGradivo()
    {
        var uporabnik = NovUporabnik();
        var id = Gradiva.Shrani(uporabnik, "skripta.pdf", Vsebina()).gradivoId!.Value;

        Assert.IsTrue(Gradiva.Izbrisi(uporabnik, id));
        Assert.IsNull(Gradiva.Najdi(uporabnik, id));
        Assert.IsFalse(Gradiva.Izbrisi(uporabnik, id));
    }

    [TestMethod]
    public void Test_Izbrisi_TujeGradivo()
    {
        var lastnik = NovUporabnik();
        var id = Gradiva.Shrani(lastnik, "skripta.pdf", Vsebina()).gradivoId!.Value;

        Assert.IsFalse(Gradiva.Izbrisi(NovUporabnik(), id));
        Assert.IsNotNull(Gradiva.Najdi(lastnik, id));
    }
}
