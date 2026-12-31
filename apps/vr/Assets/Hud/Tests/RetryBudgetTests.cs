using Hud.Core;
using NUnit.Framework;

namespace Hud.Tests
{
    public class RetryBudgetTests
    {
        [Test]
        public void OneOrTwoFailuresAreForgivenByASuccess()
        {
            var budget = new RetryBudget(3);
            budget.Fail("a");
            Assert.IsFalse(budget.Spent);
            budget.Succeed();
            budget.Fail("a");
            budget.Fail("a");
            Assert.IsFalse(budget.Spent);
            budget.Succeed();
            Assert.AreEqual(0, budget.Failures);
        }

        [Test]
        public void ThreeInARowSpendItForGood()
        {
            var budget = new RetryBudget(3);
            budget.Fail("a");
            budget.Fail("a");
            budget.Fail("a");
            Assert.IsTrue(budget.Spent);
            budget.Succeed();
            Assert.IsTrue(budget.Spent);
        }

        [Test]
        public void OnlyAChangedReasonIsNew()
        {
            var budget = new RetryBudget(5);
            Assert.IsTrue(budget.Fail("a"));
            Assert.IsFalse(budget.Fail("a"));
            Assert.IsTrue(budget.Fail("b"));
        }

        [Test]
        public void ALimitBelowOneCountsAsOne()
        {
            var budget = new RetryBudget(0);
            budget.Fail("a");
            Assert.IsTrue(budget.Spent);
        }
    }
}
