using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Jellyfin.Plugin.JellyLeon.Core.Errors;
using Microsoft.Data.Sqlite;

namespace Jellyfin.Plugin.JellyLeon.Core.Storage;

/// <summary>
/// Eigen SQLite-bestand van Core of van één module (ADR-0016). Migraties via <c>user_version</c>; vóór elke
/// migratie van een bestaand bestand een kopie na <c>PRAGMA integrity_check</c> (hooguit 3 kopieën, 30 dagen).
/// Alleen een bestand binnen de eigen mappen (<see cref="JlPaths.MagSchrijven"/>, ook na het volgen van symbolische
/// koppelingen): elk ander pad, zoals de database van de server, weigert de constructor voordat er iets geopend of
/// aangemaakt is, en elke opening controleert het opnieuw (HARDE EIS, ADR-0032). Dat geldt ook voor de bestanden die
/// SQLite ernaast schrijft (<c>-wal</c>, <c>-shm</c>, <c>-journal</c>). Een verbinding van dit type kan geen tweede database
/// koppelen (<c>ATTACH</c>, <c>VACUUM INTO</c>); buiten Core.Storage is elke andere weg naar een databaseverbinding een
/// bouwfout (JL0002, ADR-0032).
/// </summary>
internal sealed partial class JlDatabase
{
    private const int MaxKopieen = 3;
    private static readonly TimeSpan _bewaartermijn = TimeSpan.FromDays(30);
    private static readonly string[] _naastBestanden = ["", "-wal", "-shm", "-journal"];
    private readonly JlPaths _paden;
    private readonly InternalWriteScope _bestanden;
    private readonly string _connectionString;
    private readonly IReadOnlyList<string> _migraties;
    private readonly object _slot = new();
    private bool _klaar;

    public JlDatabase(JlPaths paden, string pad, IReadOnlyList<string> migraties)
    {
        ArgumentNullException.ThrowIfNull(paden);
        EisEigenPlek(paden, pad);
        _paden = paden;
        _bestanden = new InternalWriteScope(paden);
        Pad = pad;
        _migraties = migraties;
        _connectionString = new SqliteConnectionStringBuilder { DataSource = pad, Pooling = false }.ToString();
    }

    public string Pad { get; }

    public bool Bestaat => File.Exists(Pad);

    /// <summary>Voert <paramref name="werk"/> uit op een open verbinding; opslagfouten worden 503 storage_unavailable.</summary>
    public T Met<T>(Func<SqliteConnection, T> werk)
    {
        try
        {
            lock (_slot)
            {
                using var verbinding = Open();
                return werk(verbinding);
            }
        }
        catch (SqliteException)
        {
            throw Fouten.OpslagOnbeschikbaar();
        }
        catch (IOException)
        {
            throw Fouten.OpslagOnbeschikbaar();
        }
        catch (UnauthorizedAccessException)
        {
            throw Fouten.OpslagOnbeschikbaar();
        }
    }

    /// <summary>
    /// Schrijft het WAL-bestand weg en kort het in tot nul bytes. Na een verwijdering staan oude paginabeelden (met de
    /// verwijderde inhoud) anders nog in het WAL tot de volgende controle van SQLite.
    /// </summary>
    public void WisSporen() => Met(v => Voer(v, "PRAGMA wal_checkpoint(TRUNCATE);"));

    public void Met(Action<SqliteConnection> werk) => Met(v =>
    {
        werk(v);
        return 0;
    });

    public T Transactioneel<T>(Func<SqliteConnection, T> werk) => Met(v =>
    {
        using var transactie = v.BeginTransaction();
        var resultaat = werk(v);
        transactie.Commit();
        return resultaat;
    });

    /// <summary>Toetst het voorbeeld onder het schrijfslot en kopieert ook de vastgelegde WAL-pagina’s vóór de import.</summary>
    public T MetImportkopie<T>(Action<SqliteConnection> controleer, Func<SqliteConnection, T> pasToe) => Met(v =>
    {
        using var transactie = v.BeginTransaction(deferred: false);
        controleer(v);
        // De online back-up leest via een tweede verbinding. SQLite kan de verbinding met de schrijftransactie
        // niet als bron gebruiken. Het schrijfslot houdt de bron tot en met de commit op dezelfde versie.
        using (var bron = Open())
        {
            MaakKopie(bron, checked((int)Getal(bron, "PRAGMA user_version")));
        }

        var resultaat = pasToe(v);
        transactie.Commit();
        return resultaat;
    });

    public void Transactioneel(Action<SqliteConnection> werk) => Transactioneel(v =>
    {
        werk(v);
        return 0;
    });

    public static int Voer(SqliteConnection verbinding, string sql, params (string Naam, object? Waarde)[] parameters)
    {
        using var opdracht = Opdracht(verbinding, sql, parameters);
        return opdracht.ExecuteNonQuery();
    }

    public static object? Scalar(SqliteConnection verbinding, string sql, params (string Naam, object? Waarde)[] parameters)
    {
        using var opdracht = Opdracht(verbinding, sql, parameters);
        var waarde = opdracht.ExecuteScalar();
        return waarde is DBNull ? null : waarde;
    }

    public static long Getal(SqliteConnection verbinding, string sql, params (string Naam, object? Waarde)[] parameters) =>
        Convert.ToInt64(Scalar(verbinding, sql, parameters) ?? 0L, CultureInfo.InvariantCulture);

    public static List<object?[]> Rijen(SqliteConnection verbinding, string sql, params (string Naam, object? Waarde)[] parameters)
    {
        using var opdracht = Opdracht(verbinding, sql, parameters);
        using var lezer = opdracht.ExecuteReader();
        var rijen = new List<object?[]>();
        while (lezer.Read())
        {
            var rij = new object?[lezer.FieldCount];
            for (var i = 0; i < rij.Length; i++)
            {
                rij[i] = lezer.IsDBNull(i) ? null : lezer.GetValue(i);
            }

            rijen.Add(rij);
        }

        return rijen;
    }

    private static SqliteCommand Opdracht(SqliteConnection verbinding, string sql, params (string Naam, object? Waarde)[] parameters)
    {
        var opdracht = verbinding.CreateCommand();
#pragma warning disable CA2100 // SQL-tekst komt uitsluitend uit vaste tekst in de plugin; waarden gaan altijd als parameter.
        opdracht.CommandText = sql;
#pragma warning restore CA2100
        foreach (var (naam, waarde) in parameters)
        {
            opdracht.Parameters.AddWithValue(naam, waarde ?? DBNull.Value);
        }

        return opdracht;
    }

    /// <summary>
    /// De eenmalige opslagbeslissing bij de serverstart (ADR-0032, deel 1e): dezelfde eisen als de constructor en elke
    /// opening, plus de eigendomsproef op het bestaande bestand en elk bestaand naastbestand. Opent en maakt niets.
    /// </summary>
    internal static void EisVeiligBijStart(JlPaths paden, string pad)
    {
        EisEigenPlek(paden, pad);
        foreach (var suffix in _naastBestanden)
        {
            JlPaths.EisEigenBestand(pad + suffix);
        }
    }

    /// <summary>
    /// Het bestand en wat SQLite ernaast schrijft, liggen (ook na het volgen van koppelingen) in een eigen map. SQLite zet
    /// <c>-wal</c>, <c>-shm</c> en <c>-journal</c> naast het echte bestand: is <paramref name="pad"/> zelf een koppeling
    /// (a.db -&gt; b.db), dan naast b.db. Daarom telt elk naastbestand naast de opgegeven naam én naast het echte pad.
    /// </summary>
    private static void EisEigenPlek(JlPaths paden, string pad)
    {
        foreach (var suffix in _naastBestanden)
        {
            paden.EisVeiligBestand(pad + suffix);
        }

        var echt = JlPaths.EchtPad(Path.IsPathRooted(pad) ? pad : Path.Combine(Directory.GetCurrentDirectory(), pad));
        if (echt is null || _naastBestanden.Any(achtervoegsel => !paden.MagSchrijven(pad + achtervoegsel) || !paden.EchtInEigenMap(echt + achtervoegsel)))
        {
            throw new UnauthorizedAccessException("Een database buiten de eigen mappen van Jelly Leon openen is niet toegestaan.");
        }
    }

    private SqliteConnection Open()
    {
        // Bij elke opening opnieuw: een koppeling kan na het aanmaken van dit object zijn ontstaan.
        EisEigenPlek(_paden, Pad);
        if (!_klaar)
        {
            _bestanden.MaakMap(Path.GetDirectoryName(Pad)!);
            if (!File.Exists(Pad))
            {
                // Exclusieve aanmaak weigert een inmiddels verschenen bestand of koppeling; nieuwe DB is 0600.
                _bestanden.SchrijfEenmalig(Pad, []);
            }
        }

        var verbinding = OpenGecontroleerd();
        try
        {
            if (!_klaar)
            {
                Voer(verbinding, "PRAGMA journal_mode=WAL;");
                if (Migreer(verbinding))
                {
                    // Het bestand is vervangen door de gemigreerde kopie: verder op het nieuwe bestand.
                    verbinding.Dispose();
                    verbinding = OpenGecontroleerd();
                }

                _klaar = true;
            }

            return verbinding;
        }
        catch
        {
            verbinding.Dispose();
            throw;
        }
    }

    private SqliteConnection OpenGecontroleerd()
    {
        var verbinding = new SqliteConnection(_connectionString);
        verbinding.Open();
        try
        {
            // Microsoft.Data.Sqlite biedt geen NOFOLLOW-optie of beheerde bestandsidentiteit. Daarom opnieuw
            // controleren vóór de eerste PRAGMA of migratie; dit sluit de gereproduceerde padwissel vóór openen.
            EisEigenPlek(_paden, Pad);
            EisEigenPlek(_paden, verbinding.DataSource);
            SluitKoppelenUit(verbinding);
            Voer(verbinding, "PRAGMA busy_timeout=5000;");

            // Verwijderde rijen worden met nullen overschreven: anders blijft de inhoud (bijvoorbeeld een account-ID na
            // UserDeleted) in vrije pagina's van het bestand leesbaar. Geldt per verbinding.
            Voer(verbinding, "PRAGMA secure_delete=ON;");
            return verbinding;
        }
        catch
        {
            verbinding.Dispose();
            throw;
        }
    }

    /// <summary>
    /// De verbinding gaat via <see cref="Met{T}"/> naar Core en de modules. Met SQL mag die geen ander databasebestand bereiken
    /// (R-HARDE-EIS-12, ADR-0032): <c>ATTACH</c> koppelt elk pad, ook een pad dat pas bij het draaien ontstaat, en
    /// <c>VACUUM INTO</c> koppelt intern ook. Daarom mag deze verbinding geen enkele database koppelen
    /// (<c>SQLITE_LIMIT_ATTACHED</c> = 0); daarna wordt de grens teruggelezen. Gaat dat mis, dan gaat de verbinding dicht
    /// (503 storage_unavailable), nooit open met koppelen aan. De limiet geldt per verbinding en is alleen via SQLitePCL te
    /// wijzigen, en dat is buiten Core.Storage een bouwfout (JL0002).
    /// </summary>
    private static void SluitKoppelenUit(SqliteConnection verbinding)
    {
        _ = SQLitePCL.raw.sqlite3_limit(verbinding.Handle, SQLitePCL.raw.SQLITE_LIMIT_ATTACHED, 0);
        if (SQLitePCL.raw.sqlite3_limit(verbinding.Handle, SQLitePCL.raw.SQLITE_LIMIT_ATTACHED, -1) != 0)
        {
            throw new IOException("Koppelen van een tweede database is niet uit te zetten; verbinding gesloten.");
        }
    }

    /// <summary>
    /// Brengt het schema naar de laatste versie. Een nieuw (leeg) bestand migreert ter plekke. Een bestaand bestand krijgt
    /// eerst een gecontroleerde kopie met sha256; daarna draait de migratie op een werkkopie die na
    /// <c>PRAGMA integrity_check</c> met één hernoeming het origineel vervangt. Mislukt iets vóór die hernoeming, dan
    /// blijft het origineel byte-gelijk (de werkkopie wordt verwijderd). Geeft true als het bestand vervangen is.
    /// </summary>
    private bool Migreer(SqliteConnection verbinding)
    {
        var versie = (int)Getal(verbinding, "PRAGMA user_version;");
        if (versie >= _migraties.Count)
        {
            return false;
        }

        if (versie == 0)
        {
            using var transactie = verbinding.BeginTransaction();
            VoerMigratiesUit(verbinding, versie);
            transactie.Commit();
            return false;
        }

        MaakKopie(verbinding, versie);
        var werk = Pad + "." + Guid.NewGuid().ToString("N") + ".migratie";
        _bestanden.SchrijfEenmalig(werk, []);
        try
        {
            using (var doel = OpenBestaandeKopie(werk))
            {
                verbinding.BackupDatabase(doel);
                using (var transactie = doel.BeginTransaction())
                {
                    VoerMigratiesUit(doel, versie);
                    transactie.Commit();
                }

                if (!string.Equals(Scalar(doel, "PRAGMA integrity_check;") as string, "ok", StringComparison.Ordinal) ||
                    Getal(doel, "PRAGMA user_version;") != _migraties.Count)
                {
                    throw new IOException("De gemigreerde kopie van " + Path.GetFileName(Pad) + " is niet integer; origineel blijft staan.");
                }

                Voer(doel, "PRAGMA wal_checkpoint(TRUNCATE);");
            }

            foreach (var naast in _naastBestanden.Skip(1).Select(s => werk + s).Where(File.Exists))
            {
                _bestanden.Verwijder(naast);
            }

            // Pas nu het origineel aanraken: het logbestand leeg, zodat geen oude WAL-pagina's op het nieuwe bestand landen.
            Voer(verbinding, "PRAGMA wal_checkpoint(TRUNCATE);");
            verbinding.Close();
            foreach (var naast in _naastBestanden.Skip(1).Select(s => Pad + s).Where(File.Exists))
            {
                _bestanden.Verwijder(naast);
            }

            _bestanden.Publiceer(werk, Pad, overschrijven: true);
            return true;
        }
        finally
        {
            foreach (var rest in _naastBestanden.Select(s => werk + s).Where(File.Exists))
            {
                _bestanden.Verwijder(rest);
            }
        }
    }

    private void VoerMigratiesUit(SqliteConnection verbinding, int versie)
    {
        for (var i = versie; i < _migraties.Count; i++)
        {
            Voer(verbinding, _migraties[i]);
            Voer(verbinding, "PRAGMA user_version=" + (i + 1).ToString(CultureInfo.InvariantCulture) + ";");
        }
    }

    /// <summary>Schrijft de sha256 van een kopie ernaast (<c>&lt;kopie&gt;.sha256</c>, formaat van sha256sum).</summary>
    private void SchrijfHash(string kopie)
    {
        using var stroom = new FileStream(kopie, FileMode.Open, FileAccess.Read, FileShare.Read);
        var hash = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(stroom));
        _bestanden.SchrijfAtomisch(kopie + ".sha256", System.Text.Encoding.ASCII.GetBytes(hash + "  " + Path.GetFileName(kopie) + "\n"));
    }

    /// <summary>Voert dezelfde accountverwijdering uit op bestaande modulekopieën. Een kopie van vóór de tabel blijft intact.</summary>
    internal void OntkoppelInKopieen(string tabel, string sql, string account)
    {
        foreach (var pad in Directory.EnumerateFiles(Path.GetDirectoryName(Pad)!, Path.GetFileName(Pad) + ".v*.bak"))
        {
            using var kopie = OpenBestaandeKopie(pad);
            if (Getal(kopie, "SELECT COUNT(*) FROM sqlite_schema WHERE type='table' AND name=$naam", ("$naam", tabel)) != 0)
            {
                Voer(kopie, "PRAGMA secure_delete=ON;");
                Voer(kopie, sql, ("$g", account));
                Voer(kopie, "PRAGMA wal_checkpoint(TRUNCATE);");
                kopie.Close();
                SchrijfHash(pad);
            }
        }
    }

    /// <summary>De pre-migratiekopieën van dit bestand (nieuwste eerst op de stempel in de naam).</summary>
    internal IReadOnlyList<string> Kopieen() => Directory.Exists(Path.GetDirectoryName(Pad))
        ? Directory.EnumerateFiles(Path.GetDirectoryName(Pad)!, Path.GetFileName(Pad) + ".v*.bak")
            .OrderByDescending(f => Sorteersleutel(Path.GetFileName(f)), StringComparer.Ordinal).ToList()
        : [];

    /// <summary>Verwijdert één kopie met haar hashbestand; alleen een kopie van dit bestand.</summary>
    internal void VerwijderKopie(string kopie)
    {
        if (!string.Equals(Path.GetDirectoryName(kopie), Path.GetDirectoryName(Pad), StringComparison.Ordinal)
            || !Path.GetFileName(kopie).StartsWith(Path.GetFileName(Pad) + ".v", StringComparison.Ordinal)
            || !kopie.EndsWith(".bak", StringComparison.Ordinal))
        {
            throw new UnauthorizedAccessException("Alleen een eigen pre-migratiekopie kan worden verwijderd.");
        }

        _bestanden.Verwijder(kopie);
        if (File.Exists(kopie + ".sha256"))
        {
            _bestanden.Verwijder(kopie + ".sha256");
        }
    }

    private SqliteConnection OpenBestaandeKopie(string pad)
    {
        EisVeiligBijStart(_paden, pad);
        var kopie = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = pad, Mode = SqliteOpenMode.ReadWrite, Pooling = false }.ToString());
        try
        {
            kopie.Open();
            EisEigenPlek(_paden, kopie.DataSource);
            SluitKoppelenUit(kopie);
            return kopie;
        }
        catch
        {
            kopie.Dispose();
            throw;
        }
    }

    private void MaakKopie(SqliteConnection verbinding, int versie)
    {
        var uitkomst = Convert.ToString(Scalar(verbinding, "PRAGMA integrity_check;"), CultureInfo.InvariantCulture);
        if (!string.Equals(uitkomst, "ok", StringComparison.Ordinal))
        {
            throw new IOException("integrity_check van " + Path.GetFileName(Pad) + " is niet 'ok'; migratie gestopt.");
        }

        var stempel = DateTime.UtcNow.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture);
        var kopie = Pad + ".v" + versie.ToString(CultureInfo.InvariantCulture) + "." + stempel + ".bak";
        // De online back-up neemt ook vastgelegde WAL-pagina’s mee. Controleer de kopie vóór de eerste schemawijziging.
        // Een herhaling in dezelfde seconde krijgt een eigen naam.
        if (File.Exists(kopie))
        {
            kopie = Pad + ".v" + versie.ToString(CultureInfo.InvariantCulture) + "." + Guid.NewGuid().ToString("N") + "." + stempel + ".bak";
        }

        var tijdelijk = kopie + "." + Guid.NewGuid().ToString("N") + ".tmp";
        _bestanden.SchrijfEenmalig(tijdelijk, []);
        try
        {
            using (var doel = OpenBestaandeKopie(tijdelijk))
            {
                verbinding.BackupDatabase(doel);
                if (!string.Equals(Scalar(doel, "PRAGMA integrity_check;") as string, "ok", StringComparison.Ordinal) ||
                    Getal(doel, "PRAGMA user_version;") != versie)
                {
                    throw new IOException("De modulekopie is niet integer.");
                }
            }

            _bestanden.Publiceer(tijdelijk, kopie, overschrijven: false);
            SchrijfHash(kopie);
        }
        finally
        {
            if (File.Exists(tijdelijk))
            {
                _bestanden.Verwijder(tijdelijk);
            }
        }

        // Opruimen op de stempel in de naam (niet op de bestandstijd: een kopie erft de tijd van het origineel).
        // De kopie van zojuist blijft altijd staan.
        var nu = DateTime.UtcNow;
        var kopieen = new DirectoryInfo(Path.GetDirectoryName(Pad)!)
            .GetFiles(Path.GetFileName(Pad) + ".v*.bak")
            .Where(f => !string.Equals(f.FullName, kopie, StringComparison.Ordinal))
            .Select(f => (Bestand: f, Sleutel: Sorteersleutel(f.Name)))
            .OrderByDescending(k => k.Sleutel, StringComparer.Ordinal)
            .ToList();
        for (var i = 0; i < kopieen.Count; i++)
        {
            var (bestand, sleutel) = kopieen[i];
            var teOud = DateTime.TryParseExact(sleutel[..14], "yyyyMMddHHmmss", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var gemaakt)
                && nu - gemaakt > _bewaartermijn;
            if (i >= MaxKopieen - 1 || teOud)
            {
                VerwijderKopie(bestand.FullName);
            }
        }
    }

    /// <summary>Sorteersleutel van een kopie <c>&lt;db&gt;.v&lt;versie&gt;.&lt;stempel&gt;.bak</c>: stempel, dan versie (numeriek).</summary>
    private static string Sorteersleutel(string naam)
    {
        var delen = naam.Split('.');
        var stempel = delen.Length >= 3 ? delen[^2] : string.Empty;
        var versie = delen.Length >= 3 ? delen[^3].TrimStart('v') : string.Empty;
        return stempel.PadLeft(14, '0')[..14] + "." + versie.PadLeft(10, '0');
    }
}
