using System;
using System.Reflection;
using NUnit.Framework;
using Gear.Framework.Modules;

namespace Gear.Tests
{
    public sealed class NetworkReliableDeliveryTests
    {
        private static Type LoadInternal(string name) =>
            typeof(NetworkServer).Assembly.GetType("Gear.Framework.Modules." + name, throwOnError: true);

        private static object CreateWindow() => Activator.CreateInstance(LoadInternal("ReliableSequenceWindow"), nonPublic: true);

        private static bool Mark(object window, int sequence) =>
            (bool)LoadInternal("ReliableSequenceWindow").GetMethod("TryMark", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(window, new object[] { sequence });

        [Test]
        public void ReliableRetry_RemainsDeduplicatedAfterManyLaterMessages()
        {
            object window = CreateWindow();
            Assert.IsTrue(Mark(window, 1));
            for (int sequence = 2; sequence <= 2048; sequence++)
                Assert.IsTrue(Mark(window, sequence));
            Assert.IsFalse(Mark(window, 1), "ACK 丢失后的旧重试不得再次派发");
            Assert.IsFalse(Mark(window, 2048));
        }

        [Test]
        public void ReliableSequenceWindow_AcceptsUnseenSequenceAfterSparseJumpAndWraparound()
        {
            object window = CreateWindow();
            Assert.IsTrue(Mark(window, 100));
            Assert.IsTrue(Mark(window, 98));
            Assert.IsFalse(Mark(window, 98));
            Assert.IsTrue(Mark(window, 5000));
            Assert.IsTrue(Mark(window, 1), "序号跨度较大时，首次收到的帧仍须派发");
            Assert.IsFalse(Mark(window, 1), "收到过的序号仍需去重");
            window = CreateWindow();
            Assert.IsTrue(Mark(window, int.MaxValue - 1));
            Assert.IsTrue(Mark(window, int.MaxValue));
            Assert.IsTrue(Mark(window, int.MinValue), "序号跨符号边界时应继续递增");
            Assert.IsFalse(Mark(window, int.MaxValue));
        }

        [Test]
        public void ReliablePayloadSnapshot_IsIndependentFromCallerBuffer()
        {
            byte[] original = { 1, 2, 3 };
            Type payloadType = LoadInternal("ReliablePayload");
            MethodInfo snapshotMethod = payloadType.GetMethod("Snapshot", BindingFlags.Static | BindingFlags.NonPublic);
            var snapshot = (byte[])snapshotMethod.Invoke(null, new object[] { original });
            original[0] = 99;
            CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, snapshot);
            Assert.AreNotSame(original, snapshot);
            Assert.AreEqual(0, ((byte[])snapshotMethod.Invoke(null, new object[] { null })).Length);
        }
    }
}
