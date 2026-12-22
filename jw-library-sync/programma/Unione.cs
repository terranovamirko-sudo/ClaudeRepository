using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace JwSync
{
    /// <summary>Joins what was done on the phone and on the PC since the last time they were equal.</summary>
    public sealed class Merger
    {
        readonly Archive start, phone, pc, result = new Archive();

        /// <summary>Texts that were changed on both devices and are not in the result, for the user to read.</summary>
        public readonly List<string> Replaced = new List<string>();
        /// <summary>How many notes were changed on both devices and are now there twice.</summary>
        public int Doubled;

        Merger(Archive start, Archive phone, Archive pc) { this.start = start; this.phone = phone; this.pc = pc; }

        /// <param name="start">What both devices had after the last synchronization, or null if this is the first one.</param>
        public static Archive Merge(Archive start, Archive phone, Archive pc, out Merger report)
        {
            report = new Merger(start ?? new Archive(), phone, pc);
            if (phone.Print() == pc.Print()) return phone; // nothing to join, also if the user has put the same old backup on both
            report.Run(start == null);
            return report.result;
        }

        /// <summary>How many notes and highlights of the last synchronization are no longer on one side, and would be deleted from the other.</summary>
        /// <param name="all">How many the other side still has.</param>
        public static int Missing(Archive start, Archive side, Archive other, out int all)
        {
            List<string> notes = start.Notes.Keys.Where(other.Notes.ContainsKey).ToList();
            List<Mark> marks = start.Marks.Values.Where(m => other.Marks.ContainsKey(m.Guid)).ToList();
            all = notes.Count + marks.Count;
            return notes.Count(k => !side.Notes.ContainsKey(k))
                + marks.Count(m => !side.Marks.ContainsKey(m.Guid) && !side.Marks.Values.Any(x => Overlap(x, m))); // made longer or shorter, it counts as being there
        }

        /// <summary>Whether one side has texts older than those of the last synchronization, which would replace the ones of the other: somebody has restored an old backup.</summary>
        public static bool WentBack(Archive start, Archive side, Archive other)
        {
            return side.Notes.Values.Any(n =>
            {
                Note s, o;
                return start.Notes.TryGetValue(n.Guid, out s) && !n.SameWords(s) && n.ModifiedTime < s.ModifiedTime.AddMinutes(-10)
                    && other.Notes.TryGetValue(n.Guid, out o) && !n.SameWords(o);
            });
        }

        void Run(bool first)
        {
            foreach (Archive a in new[] { phone, pc, start })
                foreach (Place p in a.Places.Values) if (!result.Places.ContainsKey(p.Key)) result.Places[p.Key] = p;

            Join(start.Marks, phone.Marks, pc.Marks, result.Marks, (s, a, b) => a.Copy());
            List<Note> doubles = new List<Note>();
            Dictionary<string, string> doubleOf = new Dictionary<string, string>();
            Join(start.Notes, phone.Notes, pc.Notes, result.Notes, (s, a, b) => {
                bool phoneIsNewer = a.ModifiedTime >= b.ModifiedTime;
                Note newer = phoneIsNewer ? a : b, older = phoneIsNewer ? b : a;
                if (!older.SameWords(newer) && (s == null || !older.SameWords(s)))
                {
                    if (first) Replaced.Add("Nota \"" + (older.Title ?? "") + "\", versione " + (phoneIsNewer ? "del PC" : "del telefono") + " del " + older.Modified + ":\r\n" + (older.Text ?? ""));
                    else
                    {
                        Note copy = older.Copy();
                        copy.Guid = NameToGuid(older.Guid + "|" + older.Title + "|" + older.Text);
                        copy.Title = ((older.Title ?? "") + (phoneIsNewer ? " (versione del PC)" : " (versione del telefono)")).Trim();
                        copy.Mark = null; // a highlight belongs to one note
                        doubles.Add(copy);
                        doubleOf[copy.Guid] = older.Guid;
                    }
                }
                return newer.Copy();
            });
            // It can be there already, and even have been corrected, if the last synchronization was interrupted
            foreach (Note n in doubles) if (!result.Notes.ContainsKey(n.Guid)) result.Notes[n.Guid] = n;
            Doubled = doubles.Count;

            foreach (Note n in result.Notes.Values)
            {
                Mark m;
                if (n.Mark == null || result.Marks.ContainsKey(n.Mark)) continue;
                // The highlight was deleted on one device while the note was being edited on the other: keep both
                if (phone.Marks.TryGetValue(n.Mark, out m) || pc.Marks.TryGetValue(n.Mark, out m) || start.Marks.TryGetValue(n.Mark, out m)) result.Marks[n.Mark] = m.Copy();
                else n.Mark = null;
            }
            JoinOverlaps();
            JoinBookmarks();
            Join(start.Answers, phone.Answers, pc.Answers, result.Answers, (s, a, b) => {
                string x = a.Text ?? "", y = b.Text ?? "";
                if (y.Contains(x)) return b;
                if (!x.Contains(y)) Replaced.Add("Risposta scritta sul PC in una pubblicazione:\r\n" + y);
                return a;
            });
            JoinTags(doubleOf);
        }

        /// <summary>For every item: what only one device changed wins, and a change wins over a deletion.</summary>
        static void Join<T>(Dictionary<string, T> start, Dictionary<string, T> phone, Dictionary<string, T> pc, Dictionary<string, T> into, Func<T, T, T, T> changedOnBoth) where T : Item
        {
            foreach (string key in start.Keys.Union(phone.Keys).Union(pc.Keys).ToList())
            {
                T s, a, b;
                start.TryGetValue(key, out s); phone.TryGetValue(key, out a); pc.TryGetValue(key, out b);
                T winner = Same(a, b) || Same(b, s) ? a
                    : Same(a, s) ? b
                    : a == null ? b
                    : b == null ? a
                    : changedOnBoth(s, a, b);
                if (winner != null) into[key] = winner;
            }
        }

        static bool Same(Item x, Item y) { return x == null || y == null ? x == y : x.Content == y.Content; }

        // ---- highlights -----------------------------------------------------------------------------

        /// <summary>
        /// The two devices may have highlighted some of the same words. JW Library does not expect two highlights
        /// on one word, so these become a single one that covers all the words of both.
        /// </summary>
        void JoinOverlaps()
        {
            for (bool again = true; again;)
            {
                again = false;
                Dictionary<string, List<Mark>> byBlock = new Dictionary<string, List<Mark>>();
                foreach (Mark m in result.Marks.Values.Where(x => x.Color != 0).OrderBy(x => x.Guid, StringComparer.Ordinal))
                    foreach (string block in m.Ranges.Select(r => m.Place + "/" + r.BlockType + "/" + r.Block).Distinct())
                    {
                        List<Mark> list;
                        if (!byBlock.TryGetValue(block, out list)) byBlock[block] = list = new List<Mark>();
                        list.Add(m);
                    }
                foreach (List<Mark> list in byBlock.Values)
                    for (int i = 0; i < list.Count; i++)
                        for (int j = i + 1; j < list.Count; j++)
                        {
                            Mark x = list[i], y = list[j];
                            if (!result.Marks.ContainsKey(x.Guid) || !result.Marks.ContainsKey(y.Guid) || !Overlap(x, y) || AlreadyOverlap(phone, x, y) || AlreadyOverlap(pc, x, y)) continue;
                            bool second = !phone.Marks.ContainsKey(x.Guid) && phone.Marks.ContainsKey(y.Guid);
                            Unite(second ? y : x, second ? x : y);
                            again = true;
                        }
            }
        }

        static bool AlreadyOverlap(Archive a, Mark x, Mark y)
        {
            Mark ax, ay;
            return a.Marks.TryGetValue(x.Guid, out ax) && a.Marks.TryGetValue(y.Guid, out ay) && Overlap(ax, ay);
        }

        static bool Overlap(Mark x, Mark y)
        {
            if (x.Place != y.Place) return false;
            foreach (Range a in x.Ranges) foreach (Range b in y.Ranges) if (Overlap(a, b)) return true;
            return false;
        }

        static bool Overlap(Range a, Range b)
        {
            return a.BlockType == b.BlockType && a.Block == b.Block
                && (a.Start ?? long.MinValue) <= (b.End ?? long.MaxValue) && (b.Start ?? long.MinValue) <= (a.End ?? long.MaxValue);
        }

        void Unite(Mark keep, Mark drop)
        {
            Mark whole = keep.Copy();
            foreach (Range d in drop.Ranges)
            {
                Range r = d;
                for (int i = whole.Ranges.Count - 1; i >= 0; i--)
                {
                    Range k = whole.Ranges[i];
                    if (!Overlap(k, r)) continue;
                    r.Start = k.Start == null || r.Start == null ? null : (long?)Math.Min(k.Start.Value, r.Start.Value);
                    r.End = k.End == null || r.End == null ? null : (long?)Math.Max(k.End.Value, r.End.Value);
                    whole.Ranges.RemoveAt(i);
                }
                whole.Ranges.Add(r);
            }
            result.Marks[keep.Guid] = whole;
            result.Marks.Remove(drop.Guid);
            foreach (Note n in result.Notes.Values.Where(x => x.Mark == drop.Guid).ToList())
            {
                Note moved = n.Copy();
                moved.Mark = keep.Guid;
                result.Notes[n.Guid] = moved;
            }
        }

        // ---- bookmarks ------------------------------------------------------------------------------

        void JoinBookmarks()
        {
            List<Bookmark> waiting = new List<Bookmark>();
            Join(start.Bookmarks, phone.Bookmarks, pc.Bookmarks, result.Bookmarks, (s, a, b) => { waiting.Add(b); return a; });
            foreach (Bookmark b in waiting)
            {
                // Both devices used the same slot: the one of the PC moves to a free slot, if there is one
                if (result.Bookmarks.Values.Any(x => x.Publication == b.Publication && x.Content == b.Content)) continue;
                Bookmark moved = b.Copy();
                for (moved.Slot = 0; moved.Slot < 10 && result.Bookmarks.ContainsKey(moved.Key);) moved.Slot++;
                if (moved.Slot < 10) result.Bookmarks[moved.Key] = moved;
                else Replaced.Add("Segnalibro del PC: " + b.Title + " " + b.Snippet);
            }
        }

        // ---- tags and favourites --------------------------------------------------------------------

        void JoinTags(Dictionary<string, string> doubleOf)
        {
            foreach (string key in start.Tags.Keys.Union(phone.Tags.Keys).Union(pc.Tags.Keys).ToList())
            {
                Tag s, a, b;
                start.Tags.TryGetValue(key, out s); phone.Tags.TryGetValue(key, out a); pc.Tags.TryGetValue(key, out b);
                List<string> none = new List<string>(), sm = s == null ? none : s.Members, am = a == null ? none : a.Members, bm = b == null ? none : b.Members;
                HashSet<string> inStart = new HashSet<string>(sm), inPhone = new HashSet<string>(am), inPc = new HashSet<string>(bm);
                HashSet<string> keep = new HashSet<string>(inPhone.Union(inPc).Where(m => {
                    bool chosen = inPhone.Contains(m) && inPc.Contains(m) || !inStart.Contains(m);
                    return chosen && (m[0] != 'N' || result.Notes.ContainsKey(m.Substring(2)));
                }));
                bool stays = a != null && b != null || s == null || keep.Count > 0;
                if (!stays) continue;
                Tag any = a ?? b;
                Tag t = new Tag { Type = any.Type, Name = any.Name, Members = Order(sm, am, bm, keep) };
                foreach (KeyValuePair<string, string> d in doubleOf)
                {
                    int at = t.Members.IndexOf("N:" + d.Value);
                    if (at >= 0 && !t.Members.Contains("N:" + d.Key)) t.Members.Insert(at + 1, "N:" + d.Key);
                }
                result.Tags[key] = t;
            }
        }

        /// <summary>The device on which the order was changed decides it. What only the other one has goes next to its old neighbour.</summary>
        static List<string> Order(List<string> start, List<string> phone, List<string> pc, HashSet<string> keep)
        {
            bool phoneMoved = !SameOrder(start, phone) || SameOrder(start, pc) && start.Count == 0;
            List<string> first = phoneMoved ? phone : pc, second = phoneMoved ? pc : phone;
            List<string> order = first.Where(keep.Contains).ToList();
            HashSet<string> placed = new HashSet<string>(order);
            int after = -1;
            foreach (string m in second)
            {
                if (!keep.Contains(m)) continue;
                if (placed.Add(m)) order.Insert(++after, m);
                else after = order.IndexOf(m);
            }
            return order;
        }

        static bool SameOrder(List<string> x, List<string> y)
        {
            HashSet<string> inX = new HashSet<string>(x), inY = new HashSet<string>(y);
            return x.Where(inY.Contains).SequenceEqual(y.Where(inX.Contains));
        }

        /// <summary>Always the same identifier for the same text, so that repeating a synchronization does not make a second copy.</summary>
        static string NameToGuid(string name)
        {
            using (SHA256 hash = SHA256.Create()) return new Guid(hash.ComputeHash(Encoding.UTF8.GetBytes(name)).Take(16).ToArray()).ToString();
        }
    }
}
