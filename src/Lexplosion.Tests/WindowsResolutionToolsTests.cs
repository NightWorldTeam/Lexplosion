using Lexplosion.UI.WPF.Core.Tools;
using NUnit.Framework;

namespace Lexplosion.Tests
{
    [TestFixture]
    public sealed class WindowsResolutionToolsTests
    {
        [TestCase("854x480", 854u, 480u)]
        [TestCase("1920x1080", 1920u, 1080u)]
        [TestCase("3840x2160", 3840u, 2160u)]
        public void ParsesValidResolution(string value, uint expectedWidth, uint expectedHeight)
        {
            Assert.That(WindowsResolutionTools.TryParseResolution(value, out var width, out var height), Is.True);
            Assert.That(width, Is.EqualTo(expectedWidth));
            Assert.That(height, Is.EqualTo(expectedHeight));
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("1920")]
        [TestCase("1920x")]
        [TestCase("1920x1080x60")]
        [TestCase("-1920x1080")]
        [TestCase("0x1080")]
        [TestCase("1920x0")]
        [TestCase("4294967296x1080")]
        public void RejectsInvalidResolutionWithoutPartialDimensions(string? value)
        {
            Assert.That(WindowsResolutionTools.TryParseResolution(value, out var width, out var height), Is.False);
            Assert.That(width, Is.Zero);
            Assert.That(height, Is.Zero);
        }
    }
}
