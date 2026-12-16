using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace IronCaravan.Tests
{
    /// <summary>Team rule: gameplay code uses our own collections. Fails if a banned API sneaks in.</summary>
    public class BannedApiTests
    {
        private static readonly Regex Banned = new Regex(
            @"\bStack<|\bQueue<|\bLinkedList<|\bPriorityQueue<|\.Sort\(|\bOrderBy(Descending)?\(|\bSystem\.Linq\b",
            RegexOptions.Compiled);

        [Test]
        public void GameplayScripts_DoNotUseBannedCollections()
        {
            string root = Path.Combine("Assets", "_Project", "Scripts");
            Assert.IsTrue(Directory.Exists(root), "Scripts folder missing: " + root);

            var violations = new System.Text.StringBuilder();
            foreach (string file in Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories))
            {
                string[] lines = File.ReadAllLines(file);
                for (int i = 0; i < lines.Length; i++)
                {
                    string code = lines[i];
                    int comment = code.IndexOf("//", System.StringComparison.Ordinal);
                    if (comment >= 0) code = code.Substring(0, comment);
                    if (Banned.IsMatch(code))
                        violations.AppendLine(file + ":" + (i + 1) + "  " + lines[i].Trim());
                }
            }

            Assert.IsEmpty(violations.ToString(), "Banned API usage:\n" + violations);
        }
    }
}
