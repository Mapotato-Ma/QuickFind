using System;
using System.Collections.Generic;
using System.IO;

namespace QuickFind
{
    public sealed class SearchEngine
    {
        private static readonly StringComparison OIC = StringComparison.OrdinalIgnoreCase;
        private volatile Entry[] _files = new Entry[0];
        private volatile Entry[] _apps = new Entry[0];
        private readonly Entry[] _commands;

        public SearchEngine()
        {
            _commands = AppCatalog.BuildCommands().ToArray();
        }

        public int FileCount
        {
            get { return _files.Length; }
        }

        public int AppCount
        {
            get { return _apps.Length; }
        }

        public Entry[] Apps
        {
            get { return _apps; }
        }

        public void SetFiles(Entry[] files)
        {
            _files = files == null ? new Entry[0] : files;
        }

        public void SetApps(List<Entry> apps)
        {
            _apps = apps == null ? new Entry[0] : apps.ToArray();
        }

        public List<Entry> Query(string raw, int maxResults)
        {
            List<Entry> results = new List<Entry>();
            if (string.IsNullOrEmpty(raw))
            {
                return results;
            }

            string text = raw.Trim();
            if (text.Length == 0)
            {
                return results;
            }

            bool commandMode = text.StartsWith(">", StringComparison.Ordinal);
            string query = commandMode ? text.Substring(1).Trim() : text;

            if (commandMode && query.Length == 0)
            {
                for (int i = 0; i < _commands.Length && i < maxResults; i++)
                {
                    results.Add(_commands[i]);
                }
                return results;
            }

            string[] tokens = query.Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length == 0)
            {
                return results;
            }

            List<ScoredEntry> matches = new List<ScoredEntry>(256);

            Entry[] apps = _apps;
            for (int i = 0; i < apps.Length; i++)
            {
                int score = ScoreEntry(apps[i], query, tokens, false);
                if (score > 0)
                {
                    matches.Add(new ScoredEntry(apps[i], score));
                }
            }

            Entry[] commands = _commands;
            for (int i = 0; i < commands.Length; i++)
            {
                int score = ScoreEntry(commands[i], query, tokens, true);
                if (score > 0)
                {
                    matches.Add(new ScoredEntry(commands[i], score));
                }
            }

            Entry[] files = _files;
            for (int i = 0; i < files.Length; i++)
            {
                int score = ScoreEntry(files[i], query, tokens, false);
                if (score > 0)
                {
                    matches.Add(new ScoredEntry(files[i], score));
                }
            }

            matches.Sort(CompareScored);

            int count = Math.Min(maxResults, matches.Count);
            for (int i = 0; i < count; i++)
            {
                results.Add(matches[i].Entry);
            }
            return results;
        }

        private static int CompareScored(ScoredEntry a, ScoredEntry b)
        {
            if (a.Score != b.Score)
            {
                return b.Score.CompareTo(a.Score);
            }
            int kindA = KindRank(a.Entry.Kind);
            int kindB = KindRank(b.Entry.Kind);
            if (kindA != kindB)
            {
                return kindA.CompareTo(kindB);
            }
            int lengthA = a.Entry.Name == null ? 0 : a.Entry.Name.Length;
            int lengthB = b.Entry.Name == null ? 0 : b.Entry.Name.Length;
            if (lengthA != lengthB)
            {
                return lengthA.CompareTo(lengthB);
            }
            return string.Compare(a.Entry.Name, b.Entry.Name, StringComparison.CurrentCultureIgnoreCase);
        }

        private static int KindRank(EntryKind kind)
        {
            switch (kind)
            {
                case EntryKind.Application:
                    return 0;
                case EntryKind.Command:
                    return 1;
                case EntryKind.Folder:
                    return 2;
                case EntryKind.Web:
                    return 3;
                default:
                    return 4;
            }
        }

        private static int ScoreEntry(Entry entry, string query, string[] tokens, bool commandMode)
        {
            if (entry.Kind == EntryKind.Command && !commandMode)
            {
                return -1;
            }

            string name = entry.Name ?? "";
            string path = entry.Path ?? "";
            string keywords = entry.Keywords ?? "";

            int tokenScore = 0;
            for (int t = 0; t < tokens.Length; t++)
            {
                string token = tokens[t];
                bool inName = name.IndexOf(token, OIC) >= 0;
                bool inPath = path.IndexOf(token, OIC) >= 0;
                bool inKeywords = keywords.Length > 0 && keywords.IndexOf(token, OIC) >= 0;
                if (!inName && !inPath && !inKeywords)
                {
                    return -1;
                }
                tokenScore += inName ? 30 : (inKeywords ? 24 : 8);
            }

            int score;
            if (tokens.Length > 1)
            {
                score = 130 + tokenScore;
            }
            else if (entry.Kind == EntryKind.Command)
            {
                score = ScoreNameLoose(name, query);
                if (score < 0)
                {
                    return -1;
                }
            }
            else if (entry.Kind == EntryKind.File || entry.Kind == EntryKind.Folder)
            {
                score = ScoreNameStrict(name, query);
                int pathIndex = path.IndexOf(query, OIC);
                if (score < 0)
                {
                    if (pathIndex < 0)
                    {
                        return -1;
                    }
                    score = 240 - Math.Min(pathIndex, 120);
                }
                else if (pathIndex >= 0)
                {
                    score += 25;
                }
            }
            else
            {
                score = ScoreNameLoose(name, query);
                if (score < 0)
                {
                    int pathIndex = path.IndexOf(query, OIC);
                    if (pathIndex < 0)
                    {
                        int keywordIndex = keywords.IndexOf(query, OIC);
                        if (keywordIndex < 0)
                        {
                            return -1;
                        }
                        score = 560 - Math.Min(keywordIndex, 120);
                    }
                    else
                    {
                        score = 170;
                    }
                }
                else if (keywords.Length > 0)
                {
                    int keywordIndex = keywords.IndexOf(query, OIC);
                    if (keywordIndex >= 0 && score < 560 - Math.Min(keywordIndex, 120))
                    {
                        score = 560 - Math.Min(keywordIndex, 120);
                    }
                }
            }

            if (entry.Kind == EntryKind.Application && keywords.Length > 0)
            {
                int keywordIndex = keywords.IndexOf(query, OIC);
                if (keywordIndex >= 0)
                {
                    int keywordScore = 560 - Math.Min(keywordIndex, 120);
                    if (score < keywordScore)
                    {
                        score = keywordScore;
                    }
                }
            }

            switch (entry.Kind)
            {
                case EntryKind.Application:
                    score += 400;
                    if (entry.Origin == "StartMenu" || entry.Origin == "Desktop" || entry.Origin == "Builtin")
                    {
                        score += 5;
                    }
                    break;
                case EntryKind.Command:
                    score += 450;
                    break;
                case EntryKind.Folder:
                    score += 12;
                    break;
                case EntryKind.Web:
                    score += 200;
                    break;
            }

            score += tokenScore;
            score -= Math.Min(name.Length, 60);
            return score;
        }

        private static int ScoreNameLoose(string name, string query)
        {
            int strict = ScoreNameStrict(name, query);
            if (strict >= 0)
            {
                return strict;
            }
            int fuzzy = FuzzyScore(name, query);
            if (fuzzy > 0)
            {
                return 300 + fuzzy;
            }
            return -1;
        }

        private static int ScoreNameStrict(string name, string query)
        {
            if (string.Equals(name, query, OIC))
            {
                return 1000;
            }
            if (name.StartsWith(query, OIC))
            {
                return 760;
            }
            int index = name.IndexOf(query, OIC);
            if (index >= 0)
            {
                return 560 - Math.Min(index, 150);
            }
            return -1;
        }

        private static int FuzzyScore(string text, string query)
        {
            if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(query) || query.Length > text.Length)
            {
                return -1;
            }

            int queryIndex = 0;
            int score = 0;
            int lastIndex = -2;
            int streak = 0;

            for (int i = 0; i < text.Length && queryIndex < query.Length; i++)
            {
                char left = char.ToLowerInvariant(text[i]);
                char right = char.ToLowerInvariant(query[queryIndex]);
                if (left != right)
                {
                    continue;
                }

                score += 12;
                if (i == lastIndex + 1)
                {
                    streak++;
                    score += 6 * streak;
                }
                else
                {
                    streak = 0;
                    if (lastIndex >= 0)
                    {
                        score -= Math.Min(6, i - lastIndex - 1);
                    }
                }
                lastIndex = i;
                queryIndex++;

                if (queryIndex == query.Length)
                {
                    score += Math.Max(0, 50 - (text.Length - query.Length));
                    return Math.Max(1, score);
                }
            }
            return -1;
        }

        public static bool LooksLikeTarget(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return false;
            }
            string value = text.Trim();
            if (value.StartsWith("http://", OIC) || value.StartsWith("https://", OIC) || value.StartsWith("www.", OIC))
            {
                return true;
            }
            if (value.StartsWith("\\\\", StringComparison.Ordinal) || value.StartsWith("shell:", OIC) || value.StartsWith("ms-", OIC))
            {
                return true;
            }
            try
            {
                if (File.Exists(value) || Directory.Exists(value))
                {
                    return true;
                }
                if (value.Length >= 3 && value[1] == ':' && (value[2] == '\\' || value[2] == '/'))
                {
                    return true;
                }
            }
            catch (Exception)
            {
            }
            return false;
        }

        private sealed class ScoredEntry
        {
            public Entry Entry;
            public int Score;

            public ScoredEntry(Entry entry, int score)
            {
                this.Entry = entry;
                this.Score = score;
            }
        }
    }
}
