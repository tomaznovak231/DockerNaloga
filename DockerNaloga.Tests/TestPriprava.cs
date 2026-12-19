using Microsoft.Data.Sqlite;

namespace DockerNaloga.Tests;

[TestClass]
public class TestPriprava
{
    private static string _dbPot = "";

    [AssemblyInitialize]
    public static void Zacetek(TestContext context)
    {
        _dbPot = Path.Combine(Path.GetTempPath(), $"testna-baza-{Guid.NewGuid()}.db");
        Uporabnik.Povezava = $"Data Source={_dbPot};Foreign Keys=True;Default Timeout=30";

        Uporabnik.Inicializiraj();
        Kosarica.Inicializiraj();
        Ocene.Inicializiraj();
        Gradiva.Inicializiraj();

        using var povezava = new SqliteConnection(Uporabnik.Povezava);
        povezava.Open();

        using var ukaz = povezava.CreateCommand();

        ukaz.CommandText = @"
            CREATE TABLE IF NOT EXISTS Seznam (
                id_seznam INTEGER PRIMARY KEY AUTOINCREMENT,
                UporabnikId INTEGER NOT NULL,
                KnjigaId INTEGER NOT NULL,
                Tip TEXT NOT NULL,
                FOREIGN KEY (UporabnikId) REFERENCES Uporabnik(Id),
                FOREIGN KEY (KnjigaId) REFERENCES Knjiga(Id)
            );

            CREATE TABLE IF NOT EXISTS Rezervacija (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                UporabnikId INTEGER NOT NULL,
                KnjigaId INTEGER NOT NULL,
                Datum TEXT NOT NULL DEFAULT (datetime('now')),
                Status TEXT
            );

            CREATE TABLE IF NOT EXISTS NastavitveObvestil (
                id_obvestilo INTEGER PRIMARY KEY AUTOINCREMENT,
                UporabnikId INTEGER NOT NULL,
                OpomnikRoka INTEGER NOT NULL DEFAULT 1,
                Priporocila INTEGER NOT NULL DEFAULT 1,
                Rezervacije INTEGER NOT NULL DEFAULT 1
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
                Status TEXT
            );
        ";

        ukaz.ExecuteNonQuery();
    }

    [AssemblyCleanup]
    public static void Konec()
    {
        SqliteConnection.ClearAllPools();
        if (File.Exists(_dbPot)) File.Delete(_dbPot);
    }
}