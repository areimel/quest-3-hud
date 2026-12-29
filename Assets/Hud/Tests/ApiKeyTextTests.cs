using Hud.Core;
using NUnit.Framework;

namespace Hud.Tests
{
    public class ApiKeyTextTests
    {
        [TestCase(null, "")]
        [TestCase("", "")]
        [TestCase("   ", "")]
        [TestCase("  sk-abc123  ", "sk-abc123")]
        [TestCase("Bearer sk-abc123", "sk-abc123")]
        [TestCase("  bEaReR sk-abc123", "sk-abc123")]
        [TestCase("sk-abc\n123", "sk-abc123")]
        [TestCase("sk-abc\r\n 123\t", "sk-abc123")]
        [TestCase("sk-\u00e9\u007f\u0001abc", "sk-abc")]
        [TestCase("!~", "!~")]
        public void Clean_KeepsOnlyWhatAHeaderCanCarry(string typed, string expected)
        {
            Assert.AreEqual(expected, ApiKeyText.Clean(typed));
        }

        [TestCase(null, "")]
        [TestCase("", "")]
        [TestCase("abc", "****")]
        [TestCase("abcdefghijk", "****")]
        [TestCase("abcdefghijkl", "****ijkl")]
        [TestCase("sk-0123456789wxyz", "****wxyz")]
        public void Mask_ShowsAtMostTheLastFour(string key, string expected)
        {
            Assert.AreEqual(expected, ApiKeyText.Mask(key));
        }
    }
}
