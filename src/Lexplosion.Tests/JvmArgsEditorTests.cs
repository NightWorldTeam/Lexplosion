using Lexplosion.UI.WPF.Mvvm.Models.Modal;
using NUnit.Framework;

namespace Lexplosion.Tests
{
    public class JvmArgsEditorTests
    {
        [TestCase("-Xmx4G -Xms512m")]
        [TestCase("-XX:MaxGCPauseMillis=200")]
        [TestCase("-Xfoo=123")]
        [TestCase("-Dempty=")]
        [TestCase("-Dpath=\"C:\\Program Files\\Java\"")]
        [TestCase("--add-opens java.base/java.lang=ALL-UNNAMED")]
        public void ParseAndRebuildPreservesArgumentSyntax(string args)
        {
            var model = new JvmArgsEditorModel();

            Assert.That(model.Rebuild(model.Parse(args)), Is.EqualTo(args));
        }

        [TestCase("-Dpath=\"a b\"", true)]
        [TestCase("-Dpath=\"a b", false)]
        [TestCase("-Dtext=a\\\"b", true)]
        public void DetectsUnbalancedQuotes(string args, bool expected)
        {
            var model = new JvmArgsEditorModel();

            Assert.That(model.HasBalancedQuotes(args), Is.EqualTo(expected));
        }

        [TestCase("-Xmx4G -XX:+UseG1GC", true)]
        [TestCase("--add-opens java.base/java.lang=ALL-UNNAMED", true)]
        [TestCase("--add-opens", false)]
        [TestCase("plain text", false)]
        [TestCase("-Dpath=\"unclosed", false)]
        public void ValidatesClipboardArgumentLists(string args, bool expected)
        {
            var model = new JvmArgsEditorModel();

            Assert.That(model.IsArgumentList(args), Is.EqualTo(expected));
        }

        [Test]
        public void NewOptionWithSeparateOperandUsesSpace()
        {
            var model = new JvmArgsEditorModel();
            var entries = new System.Collections.Generic.List<JvmArgEntry> { new JvmArgEntry("-cp", "\"C:\\Program Files\\Java\"") };

            Assert.That(model.Rebuild(entries), Is.EqualTo("-cp \"C:\\Program Files\\Java\""));
        }

        [Test]
        public void MergeKeepsSeparateOperandsTogether()
        {
            var model = new JvmArgsEditorModel();
            var entries = model.Parse("--add-opens a/b=ALL-UNNAMED");
            var merged = model.MergeAndDeduplicate(entries, "--add-opens c/d=ALL-UNNAMED");

            Assert.That(model.Rebuild(merged), Is.EqualTo("--add-opens a/b=ALL-UNNAMED --add-opens c/d=ALL-UNNAMED"));
        }

        [Test]
        public void MergePreservesCaseAndDistinctValues()
        {
            var model = new JvmArgsEditorModel();
            var entries = model.Parse("-DName=1");
            var merged = model.MergeAndDeduplicate(entries, "-DName=1 -Dname=1 -DName=2");

            Assert.That(model.Rebuild(merged), Is.EqualTo("-DName=1 -Dname=1 -DName=2"));
        }
    }
}
