using Gear.Framework.Runtime.UI;
using NUnit.Framework;

namespace Gear.Tests
{
    public class WindowResultCoordinatorTests
    {
        [Test]
        public void ReleaseOfDetachedSlot_PreservesReplacement()
        {
            var results = new WindowResultCoordinator();
            Assert.IsTrue(results.TryRegister<int>("window", out var original));
            Assert.IsFalse(results.TryRegister<string>("window", out _));
            Assert.AreSame(original, results.Detach("window"));
            Assert.IsTrue(results.TryRegister<int>("window", out var replacement));

            results.Release("window", original);
            original.Cancel(null);
            Assert.IsFalse(original.Task.GetAwaiter().GetResult().HasValue);
            Assert.AreSame(replacement, results.Detach("window"));
            replacement.Complete(42);
            Assert.AreEqual(42, replacement.Task.GetAwaiter().GetResult().Value);
        }

        [Test]
        public void DetachAll_SeparatesOldWaitersFromFutureRegistrations()
        {
            var results = new WindowResultCoordinator();
            Assert.IsTrue(results.TryRegister<int>("first", out var first));
            Assert.IsTrue(results.TryRegister<string>("second", out var second));
            var detached = results.DetachAll();
            CollectionAssert.AreEquivalent(new WindowResultCoordinator.IWindowResultSlot[] { first, second }, detached);
            Assert.IsEmpty(results.DetachAll());
            Assert.IsTrue(results.TryRegister<int>("first", out var next));

            foreach (var slot in detached) slot.Cancel(null);
            Assert.IsFalse(first.Task.GetAwaiter().GetResult().HasValue);
            Assert.IsFalse(second.Task.GetAwaiter().GetResult().HasValue);
            Assert.IsFalse(next.Task.GetAwaiter().IsCompleted);
            Assert.AreSame(next, results.Detach("first"));
        }
    }
}
