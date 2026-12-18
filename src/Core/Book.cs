using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

namespace SnowmanHelper
{
    /// <summary>
    /// Precomputed decision tree of the recommended tactic. Every move was chosen by playing out the rest
    /// of the card for several candidates on every compatible layout (policy rollout).
    /// The file stores one byte per position in depth-first order; small positions are solved exactly at run time.
    /// </summary>
    public static class Book
    {
        public const int ExactLimit = 24;
        const string Resource = "SnowmanHelper.book.bin";

        static readonly Func<int, int>[] Symmetries =
        {
            i => i, i => i / 6 * 6 + 5 - i % 6, i => (4 - i / 6) * 6 + i % 6, i => 29 - i
        };
        static readonly Lazy<Dictionary<string, byte>> moves = new Lazy<Dictionary<string, byte>>(Load);

        public static int Count { get { return moves.Value.Count; } }

        static string Key(int[] board, Func<int, int> map)
        {
            var key = new char[Field.Cells];
            for (int i = 0; i < Field.Cells; i++) key[map(i)] = (char)('0' + board[i]);
            return new string(key);
        }

        /// <summary>Book move for this board or any of its mirror images, otherwise -1.</summary>
        public static int Find(int[] board)
        {
            foreach (var map in Symmetries)
            {
                byte move;
                // Every symmetry of the field is its own inverse.
                if (moves.Value.TryGetValue(Key(board, map), out move)) return map(move);
            }
            return -1;
        }

        static Dictionary<string, byte> Load()
        {
            var result = new Dictionary<string, byte>();
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(Resource))
            {
                if (stream == null) return result;
                var data = new byte[stream.Length];
                int read = 0;
                while (read < data.Length) read += stream.Read(data, read, data.Length - read);
                int position = 0;
                Unfold(new int[Field.Cells], Field.Layouts, data, ref position, result);
                if (position != data.Length) throw new InvalidDataException("Повреждено дерево решений.");
            }
            return result;
        }

        static bool Stored(int[] board, List<int> pool) { return pool.Count > ExactLimit && board.Count(Field.IsCase) < Field.Cases; }

        static void Unfold(int[] board, List<int> pool, byte[] data, ref int position, Dictionary<string, byte> result)
        {
            if (!Stored(board, pool)) return;
            byte move = data[position++];
            result[Key(board, i => i)] = move;
            foreach (var part in Split(pool, move))
            {
                board[move] = part.Key;
                Unfold(board, part.Value, data, ref position, result);
                board[move] = 0;
            }
        }

        static IEnumerable<KeyValuePair<int, List<int>>> Split(List<int> pool, int move)
        {
            for (int k = 0; k < 4; k++)
            {
                var part = pool.FindAll(m => Field.Outcome(m, move) == k);
                if (part.Count > 0) yield return new KeyValuePair<int, List<int>>(k + 1, part);
            }
        }

        // ---- Builder. Used by the tests project with --build-book, never at run time. ----

        sealed class Node
        {
            public byte Move;
            public long Cost;
            public readonly Node[] Next = new Node[5];
        }

        static int nested;
        static readonly ConcurrentDictionary<string, long> known = new ConcurrentDictionary<string, long>();

        /// <summary>Small positions are searched again instead of being played by the base tactic.</summary>
        static long Nested(int[] board, List<int> pool, Tactic tactic)
        {
            string key = Key(board, i => i);
            long cost;
            if (known.TryGetValue(key, out cost)) return cost;
            return known[key] = Build(board, pool, tactic, 6).Cost;
        }

        static int[] Closed(int[] board) { return Enumerable.Range(0, Field.Cells).Where(i => board[i] == 0).ToArray(); }

        static long Exact(int[] board, List<int> pool)
        {
            long misses;
            int left = Field.Cases - board.Count(Field.IsCase);
            Planning.Exact(pool, Closed(board), null, out misses);
            return (long)left * pool.Count + misses;
        }

        /// <summary>Total moves the base tactic needs from here over all layouts of the pool.</summary>
        static long Rollout(int[] board, List<int> pool, Tactic tactic)
        {
            if (board.Count(Field.IsCase) == Field.Cases) return 0;
            if (pool.Count <= ExactLimit) return Exact(board, pool);
            if (pool.Count <= nested) return Nested(board, pool, tactic);
            int move = new Solver(board, tactic, pool).Best;
            long cost = pool.Count;
            foreach (var part in Split(pool, move))
            {
                board[move] = part.Key;
                cost += Rollout(board, part.Value, tactic);
                board[move] = 0;
            }
            return cost;
        }

        static Node Build(int[] board, List<int> pool, Tactic tactic, int width)
        {
            if (board.Count(Field.IsCase) == Field.Cases) return new Node();
            if (pool.Count <= ExactLimit) return new Node { Cost = Exact(board, pool) };
            var solver = new Solver(board, tactic, pool);
            var candidates = new[] { solver.Best }.Concat(Planning.Promising(Closed(board), solver.Outcomes, solver.Total))
                .Distinct().Take(width).ToArray();
            // A guaranteed case is free information, and the solver always opens it first.
            if (solver.Hits[solver.Best] == solver.Total) candidates = new[] { solver.Best };
            var costs = new long[candidates.Length];
            Action<int> measure = c =>
            {
                var copy = (int[])board.Clone();
                foreach (var part in Split(pool, candidates[c]))
                {
                    copy[candidates[c]] = part.Key;
                    costs[c] += Rollout(copy, part.Value, tactic);
                    copy[candidates[c]] = 0;
                }
            };
            if (pool.Count > 400) Parallel.For(0, candidates.Length, measure);
            else for (int c = 0; c < candidates.Length; c++) measure(c);

            int move = candidates[Array.IndexOf(costs, costs.Min())];
            var node = new Node { Move = (byte)move, Cost = pool.Count };
            Parallel.ForEach(Split(pool, move), part =>
            {
                var copy = (int[])board.Clone();
                copy[move] = part.Key;
                var next = Build(copy, part.Value, tactic, width);
                node.Next[part.Key] = next;
                Interlocked.Add(ref node.Cost, next.Cost);
            });
            return node;
        }

        static void Write(Node node, int[] board, List<int> pool, List<byte> data)
        {
            if (!Stored(board, pool)) return;
            data.Add(node.Move);
            foreach (var part in Split(pool, node.Move))
            {
                board[node.Move] = part.Key;
                Write(node.Next[part.Key], board, part.Value, data);
                board[node.Move] = 0;
            }
        }

        /// <summary>Returns the serialized tree and the total number of moves over all layouts.</summary>
        public static byte[] Create(int width, int nestedLimit, out long moves)
        {
            nested = nestedLimit;
            known.Clear();
            var tactic = new Tactic { Title = "base", Immediate = false, Policy = 4, Deep = true };
            var root = Build(new int[Field.Cells], Field.Layouts, tactic, width);
            moves = root.Cost;
            var data = new List<byte>();
            Write(root, new int[Field.Cells], Field.Layouts, data);
            return data.ToArray();
        }
    }
}
