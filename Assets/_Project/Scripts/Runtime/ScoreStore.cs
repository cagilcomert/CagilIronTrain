using System;
using IronCaravan.Simulation;
using UnityEngine;

namespace IronCaravan.Runtime
{
    /// <summary>Leaderboard persistence in PlayerPrefs as JSON. Ranking itself is the Simulation Leaderboard (quick sort).</summary>
    public static class ScoreStore
    {
        private const string Key = "IronCaravan.Leaderboard.v1";
        public const int Keep = 10;

        [Serializable]
        private sealed class Row { public string name; public int score; }

        [Serializable]
        private sealed class Table { public Row[] rows = Array.Empty<Row>(); }

        public static Leaderboard Load()
        {
            var board = new Leaderboard(Keep + 1);
            var json = PlayerPrefs.GetString(Key, string.Empty);
            if (string.IsNullOrEmpty(json)) return board;

            Table table;
            try { table = JsonUtility.FromJson<Table>(json); }
            catch (ArgumentException) { return board; }
            if (table?.rows == null) return board;

            for (int i = 0; i < table.rows.Length && i < Keep; i++)
                board.Add(new LeaderboardEntry { Name = table.rows[i].name, Score = table.rows[i].score });
            board.Rank();
            return board;
        }

        /// <summary>Adds a score, keeps the best ten, saves. Returns the 1-based rank, or 0 when it did not make the table.</summary>
        public static int Submit(string name, int score)
        {
            var board = Load();
            board.Add(new LeaderboardEntry { Name = name, Score = score });
            board.Rank();

            int count = Math.Min(board.Count, Keep);
            var table = new Table { rows = new Row[count] };
            int rank = 0;
            for (int i = 0; i < count; i++)
            {
                var e = board[i];
                table.rows[i] = new Row { name = e.Name, score = e.Score };
                if (rank == 0 && e.Name == name && e.Score == score) rank = i + 1;
            }

            PlayerPrefs.SetString(Key, JsonUtility.ToJson(table));
            PlayerPrefs.Save();
            return rank;
        }
    }
}
