using Microsoft.Data.Sqlite;

namespace DockerNaloga;

// UZ14 Filtriranje in UZ15 Razvrščanje knjig.
// Eno poizvedbo sestavimo iz izbranih filtrov. Vrednosti uporabnika gredo samo v parametre (@...),
// kriterij razvrščanja pa se izbere iz fiksnega seznama, zato SQL injection ni mogoč.
public static class Katalog
{
    private static SqliteConnection Odpri()
    {
        var c = new SqliteConnection(Uporabnik.Povezava);
        c.Open();
        return c;
    }

    // q: iskalni niz (naslov, avtor ali žanr), zanr: točen žanr, cenaOd/cenaDo: razpon cene,
    // naZalogi: samo knjige, ki jih je mogoče kupiti ali izposoditi,
    // razvrsti: naslov | cena | ocena | leto (privzeto naslov), smer: narascajoce | padajoce (privzeto narascajoce).
    // Pri uspehu je sporočilo prazno ali pa pove, da ni zadetkov. Pri napaki vsebuje razlog.
    public static (bool uspeh, string sporocilo, List<object>? knjige) Poisci(
        string? q, string? zanr, decimal? cenaOd, decimal? cenaDo, bool naZalogi, string? razvrsti, string? smer)
    {
        if (cenaOd < 0 || cenaDo < 0) return (false, "Cena ne sme biti negativna.", null);
        if (cenaOd != null && cenaDo != null && cenaOd > cenaDo)
            return (false, "Najmanjša cena ne sme biti večja od največje.", null);

        // Naslov razvrščamo brez razlikovanja velikih in malih črk (SQLite to zna samo za črke brez šumnikov).
        var urejanje = (razvrsti ?? "naslov").Trim().ToLowerInvariant() switch
        {
            "naslov" => "k.Naslov COLLATE NOCASE",
            "cena" => "k.Cena",
            "ocena" => "Povprecje",
            "leto" => "k.Leto",
            _ => null
        };
        if (urejanje == null) return (false, "Razvrščanje je mogoče po: naslov, cena, ocena, leto.", null);

        var smerKljuc = (smer ?? "narascajoce").Trim().ToLowerInvariant();
        if (smerKljuc != "narascajoce" && smerKljuc != "padajoce")
            return (false, "Smer mora biti narascajoce ali padajoce.", null);
        var smerSql = smerKljuc == "padajoce" ? "DESC" : "ASC";

        using var c = Odpri();
        using var cmd = c.CreateCommand();

        var pogoji = new List<string>();
        if (!string.IsNullOrWhiteSpace(q))
        {
            pogoji.Add("(k.Naslov LIKE @q OR k.Avtor LIKE @q OR k.Zanr LIKE @q)");
            cmd.Parameters.AddWithValue("@q", $"%{q.Trim()}%");
        }
        if (!string.IsNullOrWhiteSpace(zanr))
        {
            pogoji.Add("k.Zanr = @zanr COLLATE NOCASE");
            cmd.Parameters.AddWithValue("@zanr", zanr.Trim());
        }
        if (cenaOd != null)
        {
            pogoji.Add("k.Cena >= @cenaOd");
            cmd.Parameters.AddWithValue("@cenaOd", (double)cenaOd.Value);
        }
        if (cenaDo != null)
        {
            pogoji.Add("k.Cena <= @cenaDo");
            cmd.Parameters.AddWithValue("@cenaDo", (double)cenaDo.Value);
        }
        if (naZalogi) pogoji.Add("(k.Kosov > 0 OR k.KosovIzposoja > 0)");

        var kje = pogoji.Count > 0 ? "WHERE " + string.Join(" AND ", pogoji) : "";
        cmd.CommandText = $@"
            SELECT k.Id, k.Naslov, k.Avtor, k.Zanr, k.Leto, k.Cena, k.Kosov, k.KosovIzposoja,
                   COALESCE(AVG(o.Vrednost), 0.0) AS Povprecje, COUNT(o.Id) AS StOcen
            FROM Knjiga k
            LEFT JOIN OcenaKnjige o ON o.KnjigaId = k.Id
            {kje}
            GROUP BY k.Id
            ORDER BY {urejanje} {smerSql}, k.Id";

        var rezultati = new List<object>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            var kosovNakup = r.GetInt32(6);
            var kosovIzposoja = r.GetInt32(7);
            rezultati.Add(new
            {
                Id = r.GetInt32(0),
                Naslov = r.GetString(1),
                Avtor = r.GetString(2),
                Zanr = r.IsDBNull(3) ? null : r.GetString(3),
                Leto = r.IsDBNull(4) ? (int?)null : r.GetInt32(4),
                Cena = r.GetDecimal(5),
                KosovNakup = kosovNakup,
                KosovIzposoja = kosovIzposoja,
                NaZalogi = kosovNakup > 0 || kosovIzposoja > 0,
                PovprecnaOcena = Math.Round(r.GetDouble(8), 2),
                SteviloOcen = r.GetInt32(9)
            });
        }

        return (true, rezultati.Count == 0 ? "Ni zadetkov za izbrane filtre." : "", rezultati);
    }
}
