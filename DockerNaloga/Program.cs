
using DockerNaloga;
using Microsoft.AspNetCore.Mvc;

// Ustvarimo spletno aplikacijo (ASP.NET minimal API).
var builder = WebApplication.CreateBuilder(args);

// Seja hrani podatke o prijavljenem uporabniku med zahtevki.
// Shranjuje se v pomnilniku strežnika. Po ponovnem zagonu so vsi odjavljeni.
builder.Services.AddDistributedMemoryCache();
builder.Services.AddSession();

var app = builder.Build();

// Povezavo z bazo preberemo iz appsettings.json (ConnectionStrings:Default).
// Na Azure jo nastavimo kot spremenljivko okolja ConnectionStrings__Default.
// Razred Uporabnik jo uporablja pri vseh klicih na bazo.
Uporabnik.Povezava = builder.Configuration.GetConnectionString("Default")
    ?? throw new Exception("Manjka ConnectionStrings:Default");

Uporabnik.Inicializiraj();
Kosarica.Inicializiraj();
Ocene.Inicializiraj();
Gradiva.Inicializiraj();
KnjiznicaBaza.Inicializiraj();

// Vklopi sejo. Mora biti pred endpointi.
app.UseSession();
app.UseStaticFiles();

// Testni endpoint. Preveri, ali aplikacija teče.
app.MapGet("/", () => "Hello World!");

// ---------------------------------------------------------
// 1. REGISTRACIJA
// Telo zahtevka (JSON): ime, priimek, email, geslo
// Vrne 200 ob uspehu, 400 če email že obstaja ali podatki niso veljavni.
// ---------------------------------------------------------
app.MapPost("/registracija", (RegistracijaDto d) =>
{
    var (uspeh, sporocilo) = Uporabnik.Registracija(d.Ime, d.Priimek, d.Email, d.Geslo);
    return uspeh ? Results.Ok(sporocilo) : Results.BadRequest(sporocilo);
});

// ---------------------------------------------------------
// 2. PRIJAVA
// Telo zahtevka (JSON): email, geslo
// Ob uspehu shrani Id uporabnika v sejo. Ostali endpointi iz seje preberejo, kdo je prijavljen.
// Vrne 401, če sta email ali geslo napačna.
// ---------------------------------------------------------
app.MapPost("/prijava", (PrijavaDto d, HttpContext ctx) =>
{
    var u = Uporabnik.Prijava(d.Email, d.Geslo);
    if (u == null) return Results.Unauthorized();

    ctx.Session.SetInt32("uid", u.Id);

    // Gesla (hasha) nikoli ne vračamo odjemalcu.
    return Results.Ok(new { u.Id, u.Ime, u.Priimek, u.Email, u.Vloga });
});

// ---------------------------------------------------------
// 3. ODJAVA
// Izbriše vse podatke iz seje, zato uporabnik ni več prijavljen.
// ---------------------------------------------------------
app.MapPost("/odjava", (HttpContext ctx) =>
{
    Uporabnik.Odjava(ctx.Session);
    return Results.Ok("Odjavljen.");
});

// ---------------------------------------------------------
// 4. UREJANJE PROFILA
// Telo zahtevka (JSON): ime, priimek, email
// Potrebna je prijava. Id vzamemo iz seje, tako da uporabnik ne more urejati tujega profila.
// Vrne 401, če ni prijavljen. Vrne 400, če email že uporablja drug uporabnik.
// ---------------------------------------------------------
app.MapPut("/profil", (ProfilDto d, HttpContext ctx) =>
{
    var id = ctx.Session.GetInt32("uid");
    if (id == null) return Results.Unauthorized();

    var (uspeh, sporocilo) = Uporabnik.UrejanjeProfila(id.Value, d.Ime, d.Priimek, d.Email);
    return uspeh ? Results.Ok(sporocilo) : Results.BadRequest(sporocilo);
});

// ---------------------------------------------------------
// 5. PONASTAVITEV GESLA
// Telo zahtevka (JSON): email, novoGeslo
// Poenostavljena različica. Prava različica bi poslala email z žetonom, za to bi potrebovali novo tabelo.
// ---------------------------------------------------------
app.MapPost("/ponastavitev-gesla", (PonastavitevDto d) =>
{
    var (uspeh, sporocilo) = Uporabnik.PonastavitevGesla(d.Email, d.NovoGeslo);
    return uspeh ? Results.Ok(sporocilo) : Results.BadRequest(sporocilo);
});

// ---------------------------------------------------------
// 6. BRISANJE RAČUNA
// Telo zahtevka (JSON): geslo
// Potrebna je prijava in potrditev z geslom.
// Povezani podatki (naročila, ocene, komentarji ...) se izbrišejo sami (ON DELETE CASCADE v bazi).
// Po brisanju uporabnika odjavimo.
// ---------------------------------------------------------
// [FromBody] je obvezen, ker DELETE telesa sicer ne prebere samodejno.
app.MapDelete("/racun", ([FromBody] BrisanjeDto d, HttpContext ctx) =>
{
    var id = ctx.Session.GetInt32("uid");
    if (id == null) return Results.Unauthorized();

    var (uspeh, sporocilo) = Uporabnik.BrisanjeRacuna(id.Value, d.Geslo);
    if (!uspeh) return Results.BadRequest(sporocilo);

    Uporabnik.Odjava(ctx.Session);
    return Results.Ok(sporocilo);
});

// ---------------------------------------------------------
// NAKUP: dodaj knjigo v košarico
// Telo zahtevka (JSON): knjigaId, kolicina (privzeto 1)
// Potrebna je prijava (Id iz seje). Vrne 401, če ni prijavljen.
// ---------------------------------------------------------
app.MapPost("/kosarica", (DodajVKosaricoDto d, HttpContext ctx) =>
{
    var id = ctx.Session.GetInt32("uid");
    if (id == null) return Results.Unauthorized();

    var (uspeh, sporocilo) = Kosarica.DodajVKosarico(id.Value, d.KnjigaId, d.Kolicina);
    return uspeh ? Results.Ok(sporocilo) : Results.BadRequest(sporocilo);
});

// ---------------------------------------------------------
// PREGLED KOŠARICE: vrne postavke in skupno ceno
// ---------------------------------------------------------
app.MapGet("/kosarica", (HttpContext ctx) =>
{
    var id = ctx.Session.GetInt32("uid");
    if (id == null) return Results.Unauthorized();

    var (postavke, skupaj) = Kosarica.PregledKosarice(id.Value);
    return Results.Ok(new { Postavke = postavke, Skupaj = skupaj });
});

// ---------------------------------------------------------
// Odstrani knjigo iz košarice (Id knjige je v naslovu)
// ---------------------------------------------------------
app.MapDelete("/kosarica/{knjigaId}", (int knjigaId, HttpContext ctx) =>
{
    var id = ctx.Session.GetInt32("uid");
    if (id == null) return Results.Unauthorized();

    var (uspeh, sporocilo) = Kosarica.OdstraniIzKosarice(id.Value, knjigaId);
    return uspeh ? Results.Ok(sporocilo) : Results.NotFound(sporocilo);
});

// ---------------------------------------------------------
// NAKUP: zaključi naročilo (zmanjša zalogo, status 'oddano')
// ---------------------------------------------------------
app.MapPost("/narocilo", (HttpContext ctx) =>
{
    var id = ctx.Session.GetInt32("uid");
    if (id == null) return Results.Unauthorized();

    var (uspeh, sporocilo, narociloId) = Kosarica.ZakljuciNarocilo(id.Value);
    return uspeh ? Results.Ok(new { sporocilo, narociloId }) : Results.BadRequest(sporocilo);
});

// ---------------------------------------------------------
// PREKLIC NAROČILA: samo svoje naročilo v statusu 'oddano'. Zaloga se vrne.
// ---------------------------------------------------------
app.MapPost("/narocilo/{narociloId}/preklic", (int narociloId, HttpContext ctx) =>
{
    var id = ctx.Session.GetInt32("uid");
    if (id == null) return Results.Unauthorized();

    var (uspeh, sporocilo) = Kosarica.PreklicNarocila(id.Value, narociloId);
    return uspeh ? Results.Ok(sporocilo) : Results.BadRequest(sporocilo);
});

// ---------------------------------------------------------
// BRISANJE KNJIG: samo zaposleni. Knjige, ki je izposojena ali v naročilih, ne izbriše.
// ---------------------------------------------------------
app.MapDelete("/knjige/{knjigaId}", (int knjigaId, HttpContext ctx) =>
{
    var id = ctx.Session.GetInt32("uid");
    if (id == null) return Results.Unauthorized();
    if (!Kosarica.JeZaposleni(id.Value)) return Results.StatusCode(403);

    var (uspeh, sporocilo) = Kosarica.BrisanjeKnjige(knjigaId);
    return uspeh ? Results.Ok(sporocilo) : Results.BadRequest(sporocilo);
});

// ---------------------------------------------------------
// 7. PREGLED IZPOSOJ IN ZGODOVINA
// Prikaže vse aktivne in zaključene izposoje prijavljenega uporabnika.
// ---------------------------------------------------------
app.MapGet("/izposoje", (HttpContext ctx) =>
{
    var id = ctx.Session.GetInt32("uid");
    if (id == null) return Results.Unauthorized();

    return Results.Ok(Knjiznica.PregledIzposoj(id.Value));
});

// ---------------------------------------------------------
// 8. OPOMNIK O POTEKU ROKA
// Prikaže izposoje, katerih rok poteče v naslednjih treh dneh,
// in izposoje, katerih rok je že potekel.
// Upošteva uporabnikovo nastavitev opomnikov.
// ---------------------------------------------------------
app.MapGet("/opomniki/roki", (HttpContext ctx) =>
{
    var id = ctx.Session.GetInt32("uid");
    if (id == null) return Results.Unauthorized();

    return Results.Ok(Knjiznica.PregledObvestil(id.Value));
});

// ---------------------------------------------------------
// 9. PREGLED SEZNAMA ŽELIM PREBRATI
// Prikaže knjige, ki jih je uporabnik dodal na svoj seznam.
// ---------------------------------------------------------
app.MapGet("/seznam-zelim-prebrati", (HttpContext ctx) =>
{
    var id = ctx.Session.GetInt32("uid");
    if (id == null) return Results.Unauthorized();

    return Results.Ok(Knjiznica.PregledSeznama(id.Value));
});

// ---------------------------------------------------------
// 10. DODAJANJE KNJIGE NA SEZNAM ŽELIM PREBRATI
// Id knjige je v naslovu zahtevka.
// ---------------------------------------------------------
app.MapPost("/seznam-zelim-prebrati/{knjigaId}", (int knjigaId, HttpContext ctx) =>
{
    var id = ctx.Session.GetInt32("uid");
    if (id == null) return Results.Unauthorized();

    var (uspeh, sporocilo) = Knjiznica.DodajNaSeznam(id.Value, knjigaId);

    return uspeh
        ? Results.Ok(sporocilo)
        : Results.BadRequest(sporocilo);
});

// ---------------------------------------------------------
// 11. ODSTRANJEVANJE KNJIGE S SEZNAMA ŽELIM PREBRATI
// Id vnosa na seznamu je v naslovu zahtevka.
// ---------------------------------------------------------
app.MapDelete("/seznam-zelim-prebrati/{seznamId}", (int seznamId, HttpContext ctx) =>
{
    var id = ctx.Session.GetInt32("uid");
    if (id == null) return Results.Unauthorized();

    bool uspeh = Knjiznica.OdstraniIzSeznama(id.Value, seznamId);

    return uspeh
        ? Results.Ok("Knjiga je odstranjena s seznama.")
        : Results.NotFound("Knjige ni na seznamu.");
});

// ---------------------------------------------------------
// 12. PODALJŠANJE ROKA IZPOSOJE
// Rok je mogoče podaljšati za 14 dni, če knjiga še ni vrnjena,
// rok še ni potekel in izposoja še ni bila podaljšana.
// ---------------------------------------------------------
app.MapPut("/izposoje/{izposojaId}/podaljsaj", (int izposojaId, HttpContext ctx) =>
{
    var id = ctx.Session.GetInt32("uid");
    if (id == null) return Results.Unauthorized();

    var (uspeh, sporocilo) = Knjiznica.PodaljsajRok(id.Value, izposojaId);

    return uspeh
        ? Results.Ok(sporocilo)
        : Results.BadRequest(sporocilo);
});

// PREGLED PROFILA
app.MapGet("/profil", (HttpContext ctx) =>
{
    var id = ctx.Session.GetInt32("uid");
    if (id == null) return Results.Unauthorized();

    var u = Uporabnik.NajdiPoId(id.Value);
    if (u == null) return Results.NotFound();

    return Results.Ok(new { u.Id, u.Ime, u.Priimek, u.Email, u.Vloga, u.DatumRegistracije });
});

// VNOS KNJIGE: samo zaposleni
app.MapPost("/knjige", (VnosKnjigeDto d, HttpContext ctx) =>
{
    var id = ctx.Session.GetInt32("uid");
    if (id == null) return Results.Unauthorized();
    if (!Kosarica.JeZaposleni(id.Value)) return Results.StatusCode(403);

    var (uspeh, sporocilo, knjigaId) = Kosarica.DodajKnjigo(
        id.Value, d.Naslov, d.Avtor, d.Zanr, d.Leto, d.Opis, d.Cena, d.Slika, d.KosovNakup, d.KosovIzposoja);

    return uspeh ? Results.Ok(new { sporocilo, knjigaId }) : Results.BadRequest(sporocilo);
});

// ISKANJE KNJIG: eno iskalno polje, ujema naslov/avtor/žanr
app.MapGet("/knjige/iskanje", (string? q) =>
{
    return Results.Ok(Kosarica.IskanjeKnjig(q ?? ""));
});

// IZPOSOJA KNJIGE: samoposlužna, stranka sama izbere
app.MapPost("/knjige/{knjigaId}/izposoja", (int knjigaId, HttpContext ctx) =>
{
    var id = ctx.Session.GetInt32("uid");
    if (id == null) return Results.Unauthorized();

    var (uspeh, sporocilo) = Knjiznica.IzposodiKnjigo(id.Value, knjigaId);
    return uspeh ? Results.Ok(sporocilo) : Results.BadRequest(sporocilo);
});

// Pretvori kodo iz razreda Ocene (200, 403, 404, drugo = 400) v odgovor API-ja.
static IResult OdgovorKomentar(int koda, string sporocilo) => koda switch
{
    200 => Results.Ok(sporocilo),
    403 => Results.StatusCode(403),
    404 => Results.NotFound(sporocilo),
    _ => Results.BadRequest(sporocilo)
};

// ---------------------------------------------------------
// UZ17 OCENJEVANJE KNJIG: ocena 1 do 5. Ponovna ocena posodobi staro.
// Telo zahtevka (JSON): vrednost
// ---------------------------------------------------------
app.MapPost("/knjige/{knjigaId}/ocena", (int knjigaId, OcenaDto d, HttpContext ctx) =>
{
    var id = ctx.Session.GetInt32("uid");
    if (id == null) return Results.Unauthorized();

    var (uspeh, sporocilo) = Ocene.Oceni(id.Value, knjigaId, d.Vrednost);
    return uspeh ? Results.Ok(sporocilo) : Results.BadRequest(sporocilo);
});

// Povprečna ocena in število ocen (javno, prijava ni potrebna)
app.MapGet("/knjige/{knjigaId}/ocena", (int knjigaId) =>
{
    if (!Ocene.KnjigaObstaja(knjigaId)) return Results.NotFound("Knjiga ne obstaja.");

    var (povprecje, stevilo) = Ocene.PovprecnaOcena(knjigaId);
    return Results.Ok(new { povprecje, stevilo });
});

// ---------------------------------------------------------
// UZ18 KOMENTIRANJE KNJIG: komentar dolžine 1 do 500 znakov.
// Telo zahtevka (JSON): besedilo
// ---------------------------------------------------------
app.MapPost("/knjige/{knjigaId}/komentarji", (int knjigaId, KomentarDto d, HttpContext ctx) =>
{
    var id = ctx.Session.GetInt32("uid");
    if (id == null) return Results.Unauthorized();

    var (uspeh, sporocilo, komentarId) = Ocene.DodajKomentar(id.Value, knjigaId, d.Besedilo);
    return uspeh ? Results.Ok(new { sporocilo, komentarId }) : Results.BadRequest(sporocilo);
});

// Seznam komentarjev knjige (javno), najnovejši prvi
app.MapGet("/knjige/{knjigaId}/komentarji", (int knjigaId) =>
{
    var komentarji = Ocene.PregledKomentarjev(knjigaId);
    return komentarji == null ? Results.NotFound("Knjiga ne obstaja.") : Results.Ok(komentarji);
});

// ---------------------------------------------------------
// UZ19 UREJANJE KOMENTARJEV: samo lasten komentar (tuj vrne 403).
// Telo zahtevka (JSON): besedilo
// ---------------------------------------------------------
app.MapPut("/komentarji/{komentarId}", (int komentarId, KomentarDto d, HttpContext ctx) =>
{
    var id = ctx.Session.GetInt32("uid");
    if (id == null) return Results.Unauthorized();

    var (koda, sporocilo) = Ocene.UrediKomentar(id.Value, komentarId, d.Besedilo);
    return OdgovorKomentar(koda, sporocilo);
});

// BRISANJE KOMENTARJA: lastnik ali zaposleni
app.MapDelete("/komentarji/{komentarId}", (int komentarId, HttpContext ctx) =>
{
    var id = ctx.Session.GetInt32("uid");
    if (id == null) return Results.Unauthorized();

    var (koda, sporocilo) = Ocene.IzbrisiKomentar(id.Value, komentarId, Kosarica.JeZaposleni(id.Value));
    return OdgovorKomentar(koda, sporocilo);
});

// ---------------------------------------------------------
// UZ14 FILTRIRANJE in UZ15 RAZVRŠČANJE KNJIG (javno, prijava ni potrebna)
// Vsi parametri v naslovu so neobvezni, npr.:
//   GET /knjige?zanr=Roman&cenaOd=5&cenaDo=20&naZalogi=true&razvrsti=cena&smer=padajoce
// razvrsti: naslov (privzeto), cena, ocena, leto. smer: narascajoce (privzeto) ali padajoce.
// Vrne 400, če je cena negativna ali cenaOd > cenaDo ali če je kriterij/smer neveljavna.
// ---------------------------------------------------------
app.MapGet("/knjige", (string? q, string? zanr, decimal? cenaOd, decimal? cenaDo,
                       bool? naZalogi, string? razvrsti, string? smer) =>
{
    var (uspeh, sporocilo, knjige) = Katalog.Poisci(q, zanr, cenaOd, cenaDo, naZalogi ?? false, razvrsti, smer);
    if (!uspeh) return Results.BadRequest(sporocilo);

    return Results.Ok(new
    {
        stevilo = knjige!.Count,
        sporocilo = string.IsNullOrEmpty(sporocilo) ? null : sporocilo,
        knjige
    });
});


// ---------------------------------------------------------
// UZ16 NALAGANJE LASTNIH GRADIV
// Zahtevek je multipart/form-data z datoteko (npr. polje "datoteka").
// Dovoljeno: .pdf, .doc, .docx, .ppt, .pptx, .xls, .xlsx, .txt, .odt do 50 MB. Vse ostalo (npr. .exe) vrne 400.
// ---------------------------------------------------------
app.MapPost("/gradiva", async (HttpContext ctx) =>
{
    var id = ctx.Session.GetInt32("uid");
    if (id == null) return Results.Unauthorized();

    Gradiva.DovoliVelikoTelo(ctx);
    if (!ctx.Request.HasFormContentType)
        return Results.BadRequest("Datoteko pošljite kot multipart/form-data.");

    var forma = await ctx.Request.ReadFormAsync();
    var datoteka = forma.Files.FirstOrDefault();
    if (datoteka == null) return Results.BadRequest("Datoteka manjka.");

    var napaka = Gradiva.Preveri(datoteka.FileName, datoteka.Length);
    if (napaka != null) return Results.BadRequest(napaka);

    using var pomnilnik = new MemoryStream();
    await datoteka.CopyToAsync(pomnilnik);

    var (uspeh, sporocilo, gradivoId) = Gradiva.Shrani(id.Value, datoteka.FileName, pomnilnik.ToArray());
    return uspeh ? Results.Ok(new { sporocilo, gradivoId }) : Results.BadRequest(sporocilo);
});

// Moja gradiva (brez vsebine datotek)
app.MapGet("/gradiva", (HttpContext ctx) =>
{
    var id = ctx.Session.GetInt32("uid");
    if (id == null) return Results.Unauthorized();

    return Results.Ok(Gradiva.Pregled(id.Value));
});

// Prenos lastnega gradiva (tuje ali neobstoječe vrne 404)
app.MapGet("/gradiva/{gradivoId}", (int gradivoId, HttpContext ctx) =>
{
    var id = ctx.Session.GetInt32("uid");
    if (id == null) return Results.Unauthorized();

    var gradivo = Gradiva.Najdi(id.Value, gradivoId);
    if (gradivo == null) return Results.NotFound("Gradivo ne obstaja.");

    return Results.File(gradivo.Value.vsebina, "application/octet-stream", gradivo.Value.ime);
});

// Brisanje lastnega gradiva
app.MapDelete("/gradiva/{gradivoId}", (int gradivoId, HttpContext ctx) =>
{
    var id = ctx.Session.GetInt32("uid");
    if (id == null) return Results.Unauthorized();

    return Gradiva.Izbrisi(id.Value, gradivoId)
        ? Results.Ok("Gradivo izbrisano.")
        : Results.NotFound("Gradivo ne obstaja.");
});



// ---------------------------------------------------------
// KNJIŽNICA: KONTAKTI, OBVESTILA, PRIPOROČILA, REZERVACIJE,
// VRAČILO KNJIG IN SEZNAM PREBRANIH
// ---------------------------------------------------------
app.MapGet("/kontakti", () => Results.Ok(Knjiznica.PregledKontaktov()));

app.MapGet("/nastavitve-obvestil", (HttpContext ctx) =>
{
    var id = ctx.Session.GetInt32("uid");
    return id == null ? Results.Unauthorized() : Results.Ok(Knjiznica.PregledNastavitevObvestil(id.Value));
});

app.MapPut("/nastavitve-obvestil", (NastavitveObvestilDto d, HttpContext ctx) =>
{
    var id = ctx.Session.GetInt32("uid");
    if (id == null) return Results.Unauthorized();
    var (uspeh, sporocilo) = Knjiznica.ShraniNastavitveObvestil(id.Value, d.OpomnikRoka, d.Priporocila, d.Rezervacije);
    return uspeh ? Results.Ok(sporocilo) : Results.BadRequest(sporocilo);
});

app.MapGet("/knjige/priporocila", (HttpContext ctx) =>
{
    var id = ctx.Session.GetInt32("uid");
    return id == null ? Results.Unauthorized() : Results.Ok(Knjiznica.PriporocilaKnjig(id.Value));
});

app.MapPost("/knjige/{knjigaId}/rezervacija", (int knjigaId, HttpContext ctx) =>
{
    var id = ctx.Session.GetInt32("uid");
    if (id == null) return Results.Unauthorized();
    var (uspeh, sporocilo) = Knjiznica.RezervirajKnjigo(id.Value, knjigaId);
    return uspeh ? Results.Ok(sporocilo) : Results.BadRequest(sporocilo);
});

app.MapGet("/rezervacije", (HttpContext ctx) =>
{
    var id = ctx.Session.GetInt32("uid");
    return id == null ? Results.Unauthorized() : Results.Ok(Knjiznica.PregledRezervacij(id.Value));
});

app.MapPost("/izposoje/{izposojaId}/vrni", (int izposojaId, HttpContext ctx) =>
{
    var id = ctx.Session.GetInt32("uid");
    if (id == null) return Results.Unauthorized();
    var (uspeh, sporocilo) = Knjiznica.VrniKnjigo(id.Value, izposojaId);
    return uspeh ? Results.Ok(sporocilo) : Results.BadRequest(sporocilo);
});

app.MapGet("/seznam-prebrano", (HttpContext ctx) =>
{
    var id = ctx.Session.GetInt32("uid");
    return id == null ? Results.Unauthorized() : Results.Ok(Knjiznica.PregledPrebranih(id.Value));
});

app.MapPost("/seznam-prebrano/{knjigaId}", (int knjigaId, HttpContext ctx) =>
{
    var id = ctx.Session.GetInt32("uid");
    if (id == null) return Results.Unauthorized();
    var (uspeh, sporocilo) = Knjiznica.DodajNaPrebrane(id.Value, knjigaId);
    return uspeh ? Results.Ok(sporocilo) : Results.BadRequest(sporocilo);
});

app.MapDelete("/seznam-prebrano/{seznamId}", (int seznamId, HttpContext ctx) =>
{
    var id = ctx.Session.GetInt32("uid");
    if (id == null) return Results.Unauthorized();
    return Knjiznica.OdstraniIzPrebranih(id.Value, seznamId)
        ? Results.Ok("Knjiga je odstranjena s seznama prebranih.")
        : Results.NotFound("Knjige ni na seznamu prebranih.");
});

app.MapPost("/odkup-knjig", (OddajaKnjigeDto d, HttpContext ctx) =>
{
    var id = ctx.Session.GetInt32("uid");
    if (id == null) return Results.Unauthorized();
    byte[]? fotografija = null;
    if (!string.IsNullOrWhiteSpace(d.Fotografija))
    {
        try { fotografija = Convert.FromBase64String(d.Fotografija); }
        catch (FormatException) { return Results.BadRequest("Fotografija mora biti veljaven Base64 zapis."); }
    }
    var (uspeh, sporocilo) = Knjiznica.OddajSvojoKnjigo(id.Value, d.Naslov, d.Avtor, d.Zanr, d.Leto, d.Opis, fotografija, d.ImeDatoteke);
    return uspeh ? Results.Ok(sporocilo) : Results.BadRequest(sporocilo);
});

app.MapGet("/odkup-knjig", (HttpContext ctx) =>
{
    var id = ctx.Session.GetInt32("uid");
    return id == null ? Results.Unauthorized() : Results.Ok(Knjiznica.PregledOddanihKnjig(id.Value));
});

app.Run();

// DTO-ji so preprosti razredi za podatke, ki jih odjemalec pošlje v JSON telesu zahtevka.
record RegistracijaDto(string Ime, string Priimek, string Email, string Geslo);
record PrijavaDto(string Email, string Geslo);
record ProfilDto(string Ime, string Priimek, string Email);
record PonastavitevDto(string Email, string NovoGeslo);
record BrisanjeDto(string Geslo);

record DodajVKosaricoDto(int KnjigaId, int Kolicina = 1);

record VnosKnjigeDto(
    string Naslov, string Avtor, string? Zanr, int? Leto,
    string? Opis, decimal Cena, string? Slika,
    int KosovNakup = 0, int KosovIzposoja = 0);

record OcenaDto(int Vrednost);
record KomentarDto(string? Besedilo);
record NastavitveObvestilDto(bool OpomnikRoka, bool Priporocila, bool Rezervacije);
record OddajaKnjigeDto(string Naslov, string Avtor, string? Zanr, int? Leto, string? Opis, string? Fotografija, string? ImeDatoteke);
