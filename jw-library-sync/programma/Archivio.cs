using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace JwSync
{
    /// <summary>A place in a publication: a row of the Location table.</summary>
    public sealed class Place
    {
        public static readonly string[] Columns = { "BookNumber", "ChapterNumber", "DocumentId", "Track", "IssueTagNumber", "KeySymbol", "MepsLanguage", "Type", "Specialty", "Edition" };
        public object[] Values;
        public string Title, Key;

        public Place(object[] values, string title)
        {
            Values = values;
            Title = title;
            // Empty and zero both mean "not used"
            string[] parts = values.Select(delegate(object v) { return v == null || v.Equals(0L) ? "" : Convert.ToString(v, CultureInfo.InvariantCulture); }).ToArray();
            // A Bible chapter is known by book, chapter, Bible and language: the database does not allow two of them
            if (parts[0] != "" && parts[1] != "" && parts[5] != "") parts[2] = parts[3] = parts[4] = parts[8] = parts[9] = "";
            Key = string.Join("|", parts);
        }
    }

    /// <summary>Something the user made that can be compared between the two devices.</summary>
    public abstract class Item
    {
        /// <summary>The row number in the database it was read from.</summary>
        public long Row;

        /// <summary>Everything that matters, as text. Two items with the same text are the same.</summary>
        public abstract string Content { get; }

        protected static string Join(params object[] parts)
        {
            StringBuilder text = new StringBuilder();
            foreach (object p in parts)
            {
                string s = p == null ? "" : Convert.ToString(p, CultureInfo.InvariantCulture);
                text.Append(p == null ? "-" : s.Length.ToString(CultureInfo.InvariantCulture)).Append(':').Append(s).Append(';');
            }
            return text.ToString();
        }
    }

    public struct Range
    {
        public long BlockType, Block;
        public long? Start, End;
    }

    /// <summary>A highlight. A note about some words has one too, without a colour.</summary>
    public sealed class Mark : Item
    {
        public string Guid, Place;
        public long Color, Style, Version;
        public List<Range> Ranges = new List<Range>();

        public override string Content
        {
            get
            {
                return Join(Place, Color, Style, Version) + string.Join(",", Ranges
                    .Select(delegate(Range r) { return Join(r.BlockType, r.Block, r.Start, r.End); }).OrderBy(delegate(string s) { return s; }, StringComparer.Ordinal));
            }
        }

        public Mark Copy()
        {
            Mark m = (Mark)MemberwiseClone();
            m.Ranges = new List<Range>(Ranges);
            return m;
        }
    }

    public sealed class Note : Item
    {
        public string Guid, Mark, Place, Title, Text, Modified, Created;
        public long BlockType;
        public long? Block;

        public override string Content { get { return Join(Mark, Place, Title, Text, BlockType, Block); } }
        public bool SameWords(Note other) { return (Title ?? "") == (other.Title ?? "") && (Text ?? "") == (other.Text ?? ""); }
        public Note Copy() { return (Note)MemberwiseClone(); }

        public DateTime ModifiedTime
        {
            get
            {
                DateTime t;
                return DateTime.TryParse(Modified, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out t) ? t : DateTime.MinValue;
            }
        }
    }

    public sealed class Bookmark : Item
    {
        public string Publication, Place, Title, Snippet;
        public long Slot, BlockType;
        public long? Block;

        public string Key { get { return Publication + "#" + Slot; } }
        public override string Content { get { return Join(Place, Title, Snippet, BlockType, Block); } }
        public Bookmark Copy() { return (Bookmark)MemberwiseClone(); }
    }

    /// <summary>Text typed in a box of a publication.</summary>
    public sealed class Answer : Item
    {
        public string Place, Box, Text;

        public string Key { get { return Place + "#" + Box; } }
        public override string Content { get { return Join(Text); } }
    }

    /// <summary>A tag or the list of favourites. Members are notes ("N:guid") or places ("L:place"), in the user's order.</summary>
    public sealed class Tag
    {
        public long Type, Row;
        public string Name;
        public List<string> Members = new List<string>();

        public string Key { get { return Type + "|" + Name; } }
    }

    /// <summary>What the user made in one JW Library, without the internal numbers that differ between devices.</summary>
    public sealed class Archive
    {
        public Dictionary<string, Place> Places = new Dictionary<string, Place>();
        public Dictionary<string, Mark> Marks = new Dictionary<string, Mark>();
        public Dictionary<string, Note> Notes = new Dictionary<string, Note>();
        public Dictionary<string, Bookmark> Bookmarks = new Dictionary<string, Bookmark>();
        public Dictionary<string, Answer> Answers = new Dictionary<string, Answer>();
        public Dictionary<string, Tag> Tags = new Dictionary<string, Tag>();

        const long Playlist = 2; // playlists come with media files and stay on their own device

        public static Archive Read(string path)
        {
            using (Db db = new Db(path)) return Read(db);
        }

        public static Archive Read(Db db)
        {
            Archive a = new Archive();
            Dictionary<long, string> places = new Dictionary<long, string>(), marks = new Dictionary<long, string>(), notes = new Dictionary<long, string>();
            Dictionary<long, Tag> tags = new Dictionary<long, Tag>();

            HashSet<string> has = db.Columns("Location");
            string columns = string.Join(", ", Place.Columns.Select(delegate(string c) { return has.Contains(c) ? c : "NULL"; }));
            foreach (object[] r in db.Query("SELECT LocationId, Title, " + columns + " FROM Location ORDER BY LocationId"))
            {
                Place p = new Place(r.Skip(2).ToArray(), (string)r[1]);
                places[(long)r[0]] = p.Key;
                if (!a.Places.ContainsKey(p.Key)) a.Places[p.Key] = p;
            }
            foreach (object[] r in db.Query("SELECT UserMarkId, UserMarkGuid, LocationId, ColorIndex, StyleIndex, Version FROM UserMark"))
            {
                Mark m = new Mark { Row = (long)r[0], Guid = Guid(r[1]), Place = places[(long)r[2]], Color = (long)r[3], Style = (long)r[4], Version = (long)r[5] };
                marks[(long)r[0]] = m.Guid;
                a.Marks[m.Guid] = m;
            }
            foreach (object[] r in db.Query("SELECT UserMarkId, BlockType, Identifier, StartToken, EndToken FROM BlockRange ORDER BY BlockRangeId"))
            {
                string mark;
                if (marks.TryGetValue((long)r[0], out mark))
                    a.Marks[mark].Ranges.Add(new Range { BlockType = (long)r[1], Block = (long)r[2], Start = (long?)r[3], End = (long?)r[4] });
            }
            string created = db.Columns("Note").Contains("Created") ? "Created" : "NULL";
            foreach (object[] r in db.Query("SELECT NoteId, Guid, UserMarkId, LocationId, Title, Content, LastModified, BlockType, BlockIdentifier, " + created + " FROM Note"))
            {
                Note n = new Note { Row = (long)r[0], Guid = Guid(r[1]), Title = (string)r[4], Text = (string)r[5], Modified = (string)r[6], BlockType = (long)r[7], Block = (long?)r[8], Created = (string)r[9] };
                if (r[2] != null) marks.TryGetValue((long)r[2], out n.Mark);
                if (r[3] != null) places.TryGetValue((long)r[3], out n.Place);
                notes[(long)r[0]] = n.Guid;
                a.Notes[n.Guid] = n;
            }
            foreach (object[] r in db.Query("SELECT PublicationLocationId, Slot, LocationId, Title, Snippet, BlockType, BlockIdentifier, BookmarkId FROM Bookmark"))
            {
                Bookmark b = new Bookmark { Row = (long)r[7], Publication = places[(long)r[0]], Slot = (long)r[1], Place = places[(long)r[2]], Title = (string)r[3], Snippet = (string)r[4], BlockType = (long)r[5], Block = (long?)r[6] };
                a.Bookmarks[b.Key] = b;
            }
            foreach (object[] r in db.Query("SELECT LocationId, TextTag, Value FROM InputField"))
            {
                Answer f = new Answer { Row = (long)r[0], Place = places[(long)r[0]], Box = (string)r[1], Text = (string)r[2] };
                a.Answers[f.Key] = f;
            }
            foreach (object[] r in db.Query("SELECT TagId, Type, Name FROM Tag WHERE Type <> " + Playlist))
            {
                Tag t = new Tag { Row = (long)r[0], Type = (long)r[1], Name = (string)r[2] };
                tags[(long)r[0]] = t;
                a.Tags[t.Key] = t;
            }
            foreach (object[] r in db.Query("SELECT TagId, NoteId, LocationId FROM TagMap ORDER BY TagId, Position"))
            {
                Tag t;
                string member = null;
                if (!tags.TryGetValue((long)r[0], out t)) continue;
                if (r[1] != null && notes.TryGetValue((long)r[1], out member)) member = "N:" + member;
                else if (r[2] != null && places.TryGetValue((long)r[2], out member)) member = "L:" + member;
                if (member != null && !t.Members.Contains(member)) t.Members.Add(member);
            }
            return a;
        }

        // The same identifier can be written in upper case by one device and in lower case by the other
        static string Guid(object value) { return ((string)value).ToLowerInvariant(); }

        /// <summary>The whole content as text, to compare two archives. Notes keep their dates out of it.</summary>
        public string Print()
        {
            StringBuilder text = new StringBuilder();
            Print(text, "M", Marks); Print(text, "N", Notes); Print(text, "B", Bookmarks); Print(text, "A", Answers);
            foreach (string key in Tags.Keys.OrderBy(delegate(string k) { return k; }, StringComparer.Ordinal))
                text.Append("T ").Append(key).Append(" = ").Append(string.Join(", ", Tags[key].Members)).Append('\n');
            return text.ToString();
        }

        static void Print<T>(StringBuilder text, string kind, Dictionary<string, T> items) where T : Item
        {
            foreach (string key in items.Keys.OrderBy(delegate(string k) { return k; }, StringComparer.Ordinal))
                text.Append(kind).Append(' ').Append(key).Append(" = ").Append(items[key].Content).Append('\n');
        }

        /// <summary>
        /// Changes the database so that it holds exactly what is in <paramref name="wanted"/>, touching only the rows that differ.
        /// Either everything is written, checked by reading it again, or nothing is.
        /// </summary>
        public static int Write(Db db, Archive wanted)
        {
            db.Query("PRAGMA foreign_keys=ON");
            db.Query("BEGIN IMMEDIATE");
            try
            {
                Archive now = Read(db);
                if (now.Print() == wanted.Print()) { db.Query("ROLLBACK"); return 0; }
                int broken = db.Query("PRAGMA foreign_key_check").Count;
                int changes = new ArchiveWriter(db, now, wanted).Run();
                if (db.Query("PRAGMA foreign_key_check").Count > broken) throw new InvalidOperationException("Collegamenti non validi dopo la scrittura.");
                string got = Read(db).Print(), expected = wanted.Print();
                if (got != expected) throw new InvalidOperationException("Il contenuto riletto non corrisponde a quello scritto.");
                db.Query("COMMIT");
                return changes;
            }
            catch
            {
                try { db.Query("ROLLBACK"); } catch (SqliteException) { }
                throw;
            }
        }
    }

    /// <summary>Turns one database from its present content into the wanted one.</summary>
    sealed class ArchiveWriter
    {
        readonly Db db;
        readonly Archive now, wanted;
        readonly Dictionary<string, long> places = new Dictionary<string, long>();
        readonly HashSet<string> locationColumns, noteColumns;
        int changes;

        public ArchiveWriter(Db db, Archive now, Archive wanted)
        {
            this.db = db; this.now = now; this.wanted = wanted;
            locationColumns = db.Columns("Location");
            noteColumns = db.Columns("Note");
            string columns = string.Join(", ", Place.Columns.Select(delegate(string c) { return locationColumns.Contains(c) ? c : "NULL"; }));
            foreach (object[] r in db.Query("SELECT LocationId, " + columns + " FROM Location ORDER BY LocationId DESC"))
                places[new Place(r.Skip(1).ToArray(), null).Key] = (long)r[0];
        }

        public int Run()
        {
            Dictionary<string, long> marks = now.Marks.ToDictionary(delegate(KeyValuePair<string, Mark> m) { return m.Key; }, delegate(KeyValuePair<string, Mark> m) { return m.Value.Row; });
            Dictionary<string, long> notes = now.Notes.ToDictionary(delegate(KeyValuePair<string, Note> n) { return n.Key; }, delegate(KeyValuePair<string, Note> n) { return n.Value.Row; });

            foreach (Mark m in wanted.Marks.Values)
            {
                Mark old;
                if (now.Marks.TryGetValue(m.Guid, out old) && old.Content == m.Content) continue;
                if (old == null) marks[m.Guid] = db.Insert("INSERT INTO UserMark(ColorIndex, LocationId, StyleIndex, UserMarkGuid, Version) VALUES(?,?,?,?,?)", m.Color, PlaceId(m.Place), m.Style, m.Guid, m.Version);
                else
                {
                    db.Run("UPDATE UserMark SET ColorIndex=?, LocationId=?, StyleIndex=?, Version=? WHERE UserMarkId=?", m.Color, PlaceId(m.Place), m.Style, m.Version, old.Row);
                    db.Run("DELETE FROM BlockRange WHERE UserMarkId=?", old.Row);
                }
                foreach (Range r in m.Ranges)
                    db.Run("INSERT INTO BlockRange(BlockType, Identifier, StartToken, EndToken, UserMarkId) VALUES(?,?,?,?,?)", r.BlockType, r.Block, r.Start, r.End, marks[m.Guid]);
                changes++;
            }
            foreach (Note n in wanted.Notes.Values)
            {
                Note old;
                if (now.Notes.TryGetValue(n.Guid, out old) && old.Content == n.Content) continue;
                object mark = n.Mark == null ? null : (object)marks[n.Mark], place = n.Place == null ? null : (object)PlaceId(n.Place);
                if (old != null)
                    db.Run("UPDATE Note SET UserMarkId=?, LocationId=?, Title=?, Content=?, LastModified=?, BlockType=?, BlockIdentifier=? WHERE NoteId=?",
                        mark, place, n.Title, n.Text, n.Modified, n.BlockType, n.Block, old.Row);
                else
                {
                    notes[n.Guid] = db.Insert("INSERT INTO Note(Guid, UserMarkId, LocationId, Title, Content, LastModified, BlockType, BlockIdentifier) VALUES(?,?,?,?,?,?,?,?)",
                        n.Guid, mark, place, n.Title, n.Text, n.Modified, n.BlockType, n.Block);
                    if (noteColumns.Contains("Created")) db.Run("UPDATE Note SET Created=? WHERE NoteId=?", n.Created ?? n.Modified, notes[n.Guid]);
                }
                changes++;
            }
            WriteTags(notes);
            foreach (Note n in now.Notes.Values)
            {
                if (wanted.Notes.ContainsKey(n.Guid)) continue;
                db.Run("DELETE FROM TagMap WHERE NoteId=?", n.Row);
                db.Run("DELETE FROM Note WHERE NoteId=?", n.Row);
                changes++;
            }
            foreach (Mark m in now.Marks.Values)
            {
                if (wanted.Marks.ContainsKey(m.Guid)) continue;
                db.Run("DELETE FROM BlockRange WHERE UserMarkId=?", m.Row);
                db.Run("DELETE FROM UserMark WHERE UserMarkId=?", m.Row);
                changes++;
            }
            foreach (Bookmark b in now.Bookmarks.Values)
            {
                Bookmark next;
                if (wanted.Bookmarks.TryGetValue(b.Key, out next) && next.Content == b.Content) continue;
                db.Run("DELETE FROM Bookmark WHERE BookmarkId=?", b.Row);
                changes++;
            }
            foreach (Bookmark b in wanted.Bookmarks.Values)
            {
                Bookmark old;
                if (now.Bookmarks.TryGetValue(b.Key, out old) && old.Content == b.Content) continue;
                db.Run("INSERT INTO Bookmark(LocationId, PublicationLocationId, Slot, Title, Snippet, BlockType, BlockIdentifier) VALUES(?,?,?,?,?,?,?)",
                    PlaceId(b.Place), PlaceId(b.Publication), b.Slot, b.Title, b.Snippet, b.BlockType, b.Block);
                changes++;
            }
            foreach (Answer f in now.Answers.Values)
            {
                if (wanted.Answers.ContainsKey(f.Key)) continue;
                db.Run("DELETE FROM InputField WHERE LocationId=? AND TextTag=?", f.Row, f.Box);
                changes++;
            }
            foreach (Answer f in wanted.Answers.Values)
            {
                Answer old;
                if (now.Answers.TryGetValue(f.Key, out old) && old.Content == f.Content) continue;
                if (old != null) db.Run("UPDATE InputField SET Value=? WHERE LocationId=? AND TextTag=?", f.Text, old.Row, f.Box);
                else db.Run("INSERT INTO InputField(LocationId, TextTag, Value) VALUES(?,?,?)", PlaceId(f.Place), f.Box, f.Text);
                changes++;
            }
            return changes;
        }

        void WriteTags(Dictionary<string, long> notes)
        {
            foreach (Tag t in now.Tags.Values)
            {
                if (wanted.Tags.ContainsKey(t.Key)) continue;
                db.Run("DELETE FROM TagMap WHERE TagId=?", t.Row);
                db.Run("DELETE FROM Tag WHERE TagId=?", t.Row);
                changes++;
            }
            foreach (Tag t in wanted.Tags.Values)
            {
                Tag old;
                long id;
                if (!now.Tags.TryGetValue(t.Key, out old)) id = db.Insert("INSERT INTO Tag(Type, Name) VALUES(?,?)", t.Type, t.Name);
                else if (old.Members.SequenceEqual(t.Members)) continue;
                else id = old.Row;
                db.Run("DELETE FROM TagMap WHERE TagId=?", id);
                for (int i = 0; i < t.Members.Count; i++)
                {
                    string member = t.Members[i].Substring(2);
                    bool note = t.Members[i][0] == 'N';
                    db.Run("INSERT INTO TagMap(NoteId, LocationId, TagId, Position) VALUES(?,?,?,?)", note ? (object)notes[member] : null, note ? null : (object)PlaceId(member), id, i);
                }
                changes++;
            }
        }

        /// <summary>The number of a place in this database. The place is added if it is not there.</summary>
        long PlaceId(string key)
        {
            long id;
            if (places.TryGetValue(key, out id)) return id;
            Place p = wanted.Places[key];
            List<string> columns = new List<string> { "Title" };
            List<object> values = new List<object> { p.Title };
            for (int i = 0; i < Place.Columns.Length; i++)
            {
                if (p.Values[i] == null) continue; // let the database use its own default
                if (!locationColumns.Contains(Place.Columns[i])) throw new InvalidOperationException("Questa JW Library non conosce il campo " + Place.Columns[i] + ". Aggiornala.");
                columns.Add(Place.Columns[i]);
                values.Add(p.Values[i]);
            }
            id = db.Insert("INSERT INTO Location(" + string.Join(", ", columns) + ") VALUES(" + string.Join(",", columns.Select(delegate(string c) { return "?"; })) + ")", values.ToArray());
            places[key] = id;
            return id;
        }
    }
}
