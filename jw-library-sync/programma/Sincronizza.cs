using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace JwSync
{
    /// <summary>So much is missing on one device, or so old, that the user must say whether it was done on purpose.</summary>
    public sealed class QuestionException : Exception
    {
        public readonly bool OnPhone, WentBack;
        public readonly int Missing;
        public QuestionException(bool onPhone, int missing, bool wentBack) : base("mancano " + missing + " elementi" + (wentBack ? ", testi più vecchi" : ""))
        {
            OnPhone = onPhone; Missing = missing; WentBack = wentBack;
        }
    }

    /// <summary>What a synchronization did.</summary>
    public sealed class Report
    {
        public int ToPhone, ToPc, Doubled;
        public List<string> Replaced = new List<string>();
        public bool Nothing { get { return ToPhone == 0 && ToPc == 0; } }
    }

    /// <summary>
    /// Keeps the phone's and the PC's JW Library equal. Two files remember the past: "comune.db" is the last content that
    /// both had, and "telefono.db", when it exists, is the phone's content that the PC has not taken over yet.
    /// They only move forward after the change has really arrived, so stopping at any point is harmless.
    /// </summary>
    public sealed class Engine
    {
        readonly string folder, copies, pc, pcName;
        readonly Func<bool> pcAppIsOpen;
        QuestionException question;
        bool phoneConfirmed, pcConfirmed; // what is missing there was deleted on purpose

        public Engine(string folder, string copies, string pcDatabase, string pcName, Func<bool> pcAppIsOpen)
        {
            this.folder = folder; this.copies = copies; this.pcName = pcName; this.pcAppIsOpen = pcAppIsOpen;
            pc = pcDatabase;
            Directory.CreateDirectory(folder);
        }

        string Common { get { return Path.Combine(folder, "comune.db"); } }
        string Phone { get { return Path.Combine(folder, "telefono.db"); } }
        string Work { get { return Path.Combine(folder, "lavoro"); } }

        public bool First { get { return !File.Exists(Common); } }
        /// <summary>The phone's changes are here, but JW Library on the PC has to be closed before it can take them.</summary>
        public bool Waiting { get { return File.Exists(Phone); } }

        /// <summary>Forgets the past: the next time everything is joined and nothing is deleted.</summary>
        public void Forget()
        {
            foreach (string f in new[] { Common, Phone }) if (File.Exists(f)) File.Delete(f);
        }

        /// <summary>The user's answer to the last <see cref="QuestionException"/>.</summary>
        public void Answer(bool onPurpose)
        {
            if (!onPurpose) Forget();
            else if (question.OnPhone) phoneConfirmed = true;
            else pcConfirmed = true;
        }

        static Archive Load(string file) { return File.Exists(file) ? Archive.Read(file) : null; }

        /// <summary>Whether the PC has something that the phone does not have yet.</summary>
        public bool PcHasNews()
        {
            Archive start = Load(Common), now = Archive.Read(pc);
            if (start == null) return true;
            if (!Waiting) return now.Print() != start.Print();
            Archive phone = Load(Phone);
            Merger m;
            return Merger.Merge(start, phone, now, out m).Print() != phone.Print();
        }

        /// <summary>Takes the phone's notes, gives it what is new on the PC, and checks that it really arrived.</summary>
        /// <param name="shared">Whether the user has already shared a backup by hand, because it cannot be done automatically.</param>
        public void SyncPhone(IPhone mobile, Report report, bool shared = false)
        {
            string received = Path.Combine(Work, "telefono.jwlibrary"), sent = Path.Combine(Work, "ritorno.jwlibrary");
            string unpacked = Path.Combine(Work, "telefono"), pcCopy = Path.Combine(Work, "pc.db");
            Directory.CreateDirectory(Work);
            try
            {
                Archive start = Load(Common), onPc = null, phone = null, given = null;
                for (int pass = 0; ; pass++)
                {
                    if (shared) mobile.Take(received); else mobile.Export(received);
                    string db = Package.Open(received, unpacked);
                    Archive before = phone;
                    phone = Archive.Read(db);
                    if (pass > 0 && HasLost(before, given, phone)) phone = before; // the user has nothing to do with it: give it everything once more
                    if (pass == 0)
                    {
                        if (File.Exists(pcCopy)) File.Delete(pcCopy);
                        using (Db live = new Db(pc)) live.CopyTo(pcCopy);
                        onPc = Archive.Read(pcCopy);
                        if (start != null)
                        {
                            if (!phoneConfirmed) CheckLosses(start, phone, onPc, true);
                            if (!pcConfirmed) CheckLosses(start, onPc, phone, false);
                        }
                    }
                    Merger merger;
                    Archive merged = Merger.Merge(start, phone, onPc, out merger);
                    if (pass == 0)
                    {
                        report.Doubled += merger.Doubled;
                        report.Replaced.AddRange(merger.Replaced);
                    }
                    if (merged.Print() != phone.Print())
                    {
                        if (pass == 2) throw new PhoneException("not-kept", "JW Library sul telefono non conserva tutte le modifiche");
                        if (pass == 0)
                        {
                            Keep(f => { File.Copy(received, f, true); }, "telefono");
                            report.ToPhone += Difference(phone, merged);
                        }
                        using (Db copy = new Db(db)) Archive.Update(copy, a => merged);
                        Package.Close(unpacked, sent);
                        given = merged;
                        try { mobile.Restore(sent); }
                        catch (PhoneException e) { if (e.Code != "no-result" || shared) throw; } // the app did not say how it ended: we are going to see it
                        if (!shared) continue; // look again at what the phone has now
                    }
                    // The phone has everything the PC had: from here on that is what they have in common
                    Put(db, Phone);
                    Put(pcCopy, Common);
                    phoneConfirmed = pcConfirmed = false;
                    return;
                }
            }
            finally
            {
                try { mobile.Close(); } catch (PhoneException) { }
                try { Directory.Delete(Work, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }

        /// <summary>Gives the PC what came from the phone. Returns false if JW Library on the PC has to be closed first.</summary>
        public bool UpdatePc(Report report)
        {
            if (!Waiting) return true;
            Archive start = Load(Common), phone = Load(Phone), now = Archive.Read(pc);
            Merger merger;
            Archive merged = Merger.Merge(start, phone, now, out merger);
            if (merged.Print() != now.Print())
            {
                // The app would not show the changes, and could write an old text over a new one
                if (pcAppIsOpen()) return false;
                Keep(f => { Package.Make(pc, Path.Combine(folder, "copia"), f, pcName); Directory.Delete(Path.Combine(folder, "copia"), true); }, "PC");
                using (Db live = new Db(pc)) Archive.Update(live, a => Merger.Merge(start, phone, a, out merger));
                report.ToPc += Difference(now, merged);
                foreach (string text in merger.Replaced) if (!report.Replaced.Contains(text)) report.Replaced.Add(text);
                report.Doubled = Math.Max(report.Doubled, merger.Doubled);
            }
            Put(Phone, Common);
            File.Delete(Phone);
            return true;
        }

        void CheckLosses(Archive start, Archive side, Archive other, bool isPhone)
        {
            int all, missing = Merger.Missing(start, side, other, out all);
            question = new QuestionException(isPhone, missing, Merger.WentBack(start, side, other));
            if (question.WentBack || IsMuch(missing, all)) throw question;
        }

        static bool IsMuch(int missing, int all) { return missing >= 10 || missing > 0 && missing == all; }

        /// <summary>Whether much of what the phone had, and was given back, is no longer there after a restore.</summary>
        static bool HasLost(Archive before, Archive given, Archive now)
        {
            List<string> notes = before.Notes.Keys.Where(given.Notes.ContainsKey).ToList(), marks = before.Marks.Keys.Where(given.Marks.ContainsKey).ToList();
            return IsMuch(notes.Count(k => !now.Notes.ContainsKey(k)) + marks.Count(k => !now.Marks.ContainsKey(k)), notes.Count + marks.Count);
        }

        /// <summary>How many things of the user are different.</summary>
        static int Difference(Archive before, Archive after)
        {
            HashSet<string> lines = new HashSet<string>(before.Print().Split('\n')), other = new HashSet<string>(after.Print().Split('\n'));
            HashSet<string> keys = new HashSet<string>();
            foreach (string line in lines.Where(l => !other.Contains(l)).Concat(other.Where(l => !lines.Contains(l))))
                if (line.Length > 0 && line[0] != 'T') keys.Add(line.Substring(0, line.IndexOf(" = ", StringComparison.Ordinal)));
            return Math.Max(keys.Count, 1);
        }

        static void Put(string from, string to)
        {
            string temporary = to + ".nuovo";
            File.Copy(from, temporary, true);
            if (File.Exists(to)) File.Replace(temporary, to, null); // in one step: there is never a moment without the file
            else File.Move(temporary, to);
        }

        // ---- safety copies --------------------------------------------------------------------------

        const string FirstCopy = "Prima della prima sincronizzazione";

        /// <summary>Saves a backup that JW Library can restore. The oldest ones are removed, except the very first: 60 remain, or fewer if they are large.</summary>
        void Keep(Action<string> save, string side)
        {
            Directory.CreateDirectory(copies);
            string first = Path.Combine(copies, FirstCopy + " - " + side + ".jwlibrary");
            save(File.Exists(first) ? Path.Combine(copies, DateTime.Now.ToString("yyyy-MM-dd HH.mm.ss") + " - " + side + ".jwlibrary") : first);
            long size = 0;
            int count = 0;
            foreach (string old in Directory.GetFiles(copies, "????-??-?? ??.??.?? - *.jwlibrary").OrderByDescending(f => Path.GetFileName(f)))
            {
                size += new FileInfo(old).Length;
                if (++count > 60 || count > 6 && size > 1000000000) File.Delete(old);
            }
        }

        /// <summary>Writes the texts that were replaced to a file that the user can read, and returns its path.</summary>
        public string WriteReplaced(Report report)
        {
            Directory.CreateDirectory(copies);
            string file = Path.Combine(copies, DateTime.Now.ToString("yyyy-MM-dd HH.mm.ss") + " - testi sostituiti.txt");
            File.WriteAllText(file, "Questi testi erano diversi sul telefono e sul PC. In JW Library è rimasta l'altra versione.\r\n\r\n"
                + string.Join("\r\n\r\n----------------------------------------\r\n\r\n", report.Replaced), new UTF8Encoding(true));
            return file;
        }
    }
}
