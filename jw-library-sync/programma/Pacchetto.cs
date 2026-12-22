using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace JwSync
{
    /// <summary>Opens and makes .jwlibrary files, the backups of JW Library: zip files with a database and a description.</summary>
    public static class Package
    {
        public const string Database = "userData.db", Description = "manifest.json";

        /// <summary>Unpacks a backup into an empty folder and returns the path of its database.</summary>
        public static string Open(string file, string folder)
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
            Directory.CreateDirectory(folder);
            using (ZipArchive zip = ZipFile.OpenRead(file))
                foreach (ZipArchiveEntry entry in zip.Entries)
                {
                    if (entry.Name.Length == 0) continue;
                    if (entry.Name != entry.FullName) throw new InvalidDataException("Il backup contiene cartelle: " + entry.FullName);
                    entry.ExtractToFile(Path.Combine(folder, entry.Name));
                }
            string db = Path.Combine(folder, Database);
            if (!File.Exists(db) || !File.Exists(Path.Combine(folder, Description))) throw new InvalidDataException("Il backup di JW Library non è completo.");
            Settle(db);
            return db;
        }

        /// <summary>
        /// The app often leaves its latest changes in a second file (userData.db-wal). This moves them into the
        /// database, so that from here on one file holds everything.
        /// </summary>
        public static void Settle(string path)
        {
            using (Db db = new Db(path))
            {
                db.Query("PRAGMA wal_checkpoint(TRUNCATE)");
                db.Query("PRAGMA journal_mode=DELETE");
                if ((string)db.Value("PRAGMA quick_check") != "ok") throw new InvalidDataException("L'archivio delle note è danneggiato.");
            }
            foreach (string extra in new[] { "-wal", "-shm" }) if (File.Exists(path + extra)) File.Delete(path + extra);
        }

        /// <summary>Packs a folder made by <see cref="Open"/> again, after its database has changed.</summary>
        public static void Close(string folder, string file)
        {
            Settle(Path.Combine(folder, Database));
            string description = Path.Combine(folder, Description), text = File.ReadAllText(description);
            Regex hash = new Regex("(\"hash\"\\s*:\\s*\")[^\"]*(\")");
            if (!hash.IsMatch(text)) throw new InvalidDataException("La descrizione del backup è cambiata: manca il codice di controllo.");
            string code = Hash(Path.Combine(folder, Database));
            File.WriteAllText(description, hash.Replace(text, m => m.Groups[1].Value + code + m.Groups[2].Value));
            Zip(file, Directory.GetFiles(folder));
        }

        /// <summary>Makes a backup of the JW Library of this PC that the app can restore.</summary>
        public static void Make(string liveDatabase, string work, string file, string device)
        {
            if (Directory.Exists(work)) Directory.Delete(work, true);
            Directory.CreateDirectory(work);
            string copy = Path.Combine(work, Database), modified;
            object version;
            using (Db live = new Db(liveDatabase)) live.CopyTo(copy);
            using (Db db = new Db(copy))
            {
                modified = Convert.ToString(db.Value("SELECT LastModified FROM LastModified"), CultureInfo.InvariantCulture);
                version = db.Value("PRAGMA user_version");
            }
            string today = DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            string name = Regex.Replace(device, "[^A-Za-z0-9_-]", "_");
            File.WriteAllText(Path.Combine(work, Description), "{\"name\":\"UserdataBackup_" + today + "_" + name + "\",\"creationDate\":\"" + today
                + "\",\"version\":1,\"type\":0,\"userDataBackup\":{\"lastModifiedDate\":\"" + modified + "\",\"deviceName\":\"" + name
                + "\",\"databaseName\":\"" + Database + "\",\"hash\":\"" + Hash(copy) + "\",\"schemaVersion\":" + version + "}}");
            List<string> files = new List<string>(Directory.GetFiles(work));
            // Pictures and recordings of the playlists live next to the database
            files.AddRange(Directory.GetFiles(Path.GetDirectoryName(liveDatabase)).Where(f => !Path.GetFileName(f).StartsWith(Database, StringComparison.OrdinalIgnoreCase)));
            Zip(file, files);
        }

        static void Zip(string file, IEnumerable<string> files)
        {
            if (File.Exists(file)) File.Delete(file);
            using (ZipArchive zip = ZipFile.Open(file, ZipArchiveMode.Create))
                foreach (string f in files) zip.CreateEntryFromFile(f, Path.GetFileName(f));
        }

        static string Hash(string file)
        {
            using (SHA256 sha = SHA256.Create())
            using (FileStream stream = File.OpenRead(file))
                return string.Concat(sha.ComputeHash(stream).Select(b => b.ToString("x2")));
        }
    }
}
