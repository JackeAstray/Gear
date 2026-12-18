using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using NUnit.Framework;

namespace Gear.Tests
{
    public sealed class AddressablesUploadStateTests
    {
        private string root;
        private MethodInfo read;
        private MethodInfo write;

        [SetUp]
        public void SetUp()
        {
            root = Path.Combine(Path.GetTempPath(), "gear-addressables-state-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            var type = Assembly.Load("Gear.Editor.Framework").GetType(
                "Gear.EditorTools.Addressables.AddressablesCdnUploader", throwOnError: true);
            read = type.GetMethod("ReadUploadState", BindingFlags.NonPublic | BindingFlags.Static);
            write = type.GetMethod("WriteUploadState", BindingFlags.NonPublic | BindingFlags.Static);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }

        [Test]
        public void ReadUploadState_CompatibleWithLegacyCacheFormat()
        {
            string path = Path.Combine(root, "state.json");
            File.WriteAllText(path, "{\"files\":{\"cdn/key\":\"abc123\"}}");
            var state = (Dictionary<string, string>)read.Invoke(null, new object[] { path });
            Assert.AreEqual("abc123", state["cdn/key"]);
        }

        [Test]
        public void WriteAndReadUploadState_RoundTripsEscapedKeys()
        {
            string path = Path.Combine(root, "state.json");
            var expected = new Dictionary<string, string>
            {
                { "cdn/\"quoted\"\\path", "a1b2c3" },
                { "other/key", "d4e5f6" },
            };
            write.Invoke(null, new object[] { path, expected });
            var actual = (Dictionary<string, string>)read.Invoke(null, new object[] { path });
            CollectionAssert.AreEquivalent(expected, actual);
        }

        [Test]
        public void FailedStateReplacement_PreservesExistingDestination()
        {
            string path = Path.Combine(root, "state.json");
            Directory.CreateDirectory(path);
            string content = Path.Combine(path, "keep.txt");
            File.WriteAllText(content, "preserved");
            Assert.Throws<TargetInvocationException>(() => write.Invoke(
                null, new object[] { path, new Dictionary<string, string>() }));
            Assert.AreEqual("preserved", File.ReadAllText(content));
            CollectionAssert.IsEmpty(Directory.GetFiles(root, "*.tmp"));
        }

        [Test]
        public void Plan_RejectsConflictingKeysAndDeduplicatesIdenticalFiles()
        {
            string first = Artifact("a", "shared.bundle", "original");
            string second = Artifact("b", "shared.bundle", "original");
            var args = new object[] { new[] { first, second }, "release/", null, null };
            Assert.That(Invoke("TryPlanUpload", args), Is.EqualTo(true));
            Assert.That((System.Collections.IDictionary)args[2], Has.Count.EqualTo(1));

            File.WriteAllText(second, "different");
            Assert.That(Invoke("TryPlanUpload", args), Is.EqualTo(false));
            Assert.That((System.Collections.IDictionary)args[2], Is.Empty);
            Assert.That((string)args[3], Does.Contain(first).And.Contain(second));
        }

        [Test]
        public void ChangedEndpointOrBucket_DoesNotReuseExistingUpload()
        {
            var plan = Plan(Artifact("a", "first.bundle", "content"));
            string original = Prefix("https://oss-a.example.com", "bucket-a");
            var state = new Dictionary<string, string> { [original + "release/first.bundle"] = plan["release/first.bundle"].Hash };
            Assert.That(Pending(plan, original, state), Is.Empty);
            Assert.That(Pending(plan, Prefix("https://oss-b.example.com", "bucket-a"), state), Has.Count.EqualTo(1));
            Assert.That(Pending(plan, Prefix("https://oss-a.example.com", "bucket-b"), state), Has.Count.EqualTo(1));
        }

        [Test]
        public void PartialFailure_RetriesOnlyUnconfirmedArtifacts()
        {
            var plan = Plan(Artifact("a", "good.bundle", "good"), Artifact("a", "failed.bundle", "failed"));
            string prefix = Prefix("https://oss-a.example.com", "bucket-a");
            var state = new Dictionary<string, string> { ["other-target/key"] = "old" };
            var errors = new List<string>();
            Func<string, byte[], string> put = (key, data) => key.EndsWith("failed.bundle", StringComparison.Ordinal) ? "failure" : null;
            Assert.That(Invoke("UploadPending", Pending(plan, prefix, state), prefix, state, put, errors, null), Is.EqualTo(1));
            Assert.That(errors, Has.Count.EqualTo(1));
            Assert.That(state[prefix + "release/good.bundle"], Is.EqualTo(plan["release/good.bundle"].Hash));
            Assert.That(state.ContainsKey(prefix + "release/failed.bundle"), Is.False);
            Assert.That(state["other-target/key"], Is.EqualTo("old"));
            Assert.That(Pending(plan, prefix, state)[0].Key, Is.EqualTo("release/failed.bundle"));
            Assert.That(Pending(plan, prefix, state), Has.Count.EqualTo(1));
        }

        [Test]
        public void ChangedArtifact_IsRejectedBeforeSending()
        {
            string file = Artifact("a", "changed.bundle", "original");
            var plan = Plan(file);
            File.WriteAllText(file, "changed");
            var state = new Dictionary<string, string>();
            var errors = new List<string>();
            Func<string, byte[], string> put = (key, data) => throw new AssertionException("Unexpected upload");
            Assert.That(Invoke("UploadPending", Pending(plan, "target/", state), "target/", state, put, errors, null), Is.EqualTo(0));
            Assert.That(errors, Has.Count.EqualTo(1));
            Assert.That(state, Is.Empty);
        }

        [TestCase("unchanged", true)]
        [TestCase("changed", false)]
        [TestCase("missing", false)]
        [TestCase("extra", false)]
        public void BuildManifest_ValidatesCurrentArtifacts(string change, bool accepted)
        {
            string bundle = Artifact("build", "asset.bundle", "original");
            string catalog = Artifact("remote", "catalog_1.hash", "hash");
            var paths = new List<string> { bundle, catalog };
            var expected = new Newtonsoft.Json.Linq.JObject();
            foreach (var item in Plan(paths.ToArray()))
                expected.Add(Path.GetFileName(item.Value.Path), item.Value.Hash);
            var manifest = new Newtonsoft.Json.Linq.JObject { ["uploadArtifacts"] = expected };

            if (change == "changed") File.WriteAllText(catalog, "other");
            if (change == "missing") paths.Remove(bundle);
            if (change == "extra") paths.Add(Artifact("remote", "extra.bundle", "extra"));

            var args = new object[] { manifest, "release/", Plan(paths.ToArray()), null };
            Assert.That(Invoke("ValidateManifestArtifacts", args), Is.EqualTo(accepted));
            if (!accepted)
                Assert.That((string)args[3], Does.Contain(change == "changed" ? "catalog_1.hash" :
                    change == "missing" ? "asset.bundle" : "extra.bundle"));
        }

        [Test]
        public void BuildManifest_AllowsLegacyButRejectsMalformedArtifactMap()
        {
            var manifest = new Newtonsoft.Json.Linq.JObject();
            var args = new object[] { manifest, "release/", Plan(Artifact("build", "asset.bundle", "data")), null };
            Assert.That(Invoke("ValidateManifestArtifacts", args), Is.EqualTo(true));
            manifest["uploadArtifacts"] = new Newtonsoft.Json.Linq.JArray();
            Assert.That(Invoke("ValidateManifestArtifacts", args), Is.EqualTo(false));
        }

        private string Artifact(string folder, string name, string contents)
        {
            string directory = Path.Combine(root, folder);
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, name);
            File.WriteAllText(path, contents);
            return path;
        }

        private Dictionary<string, (string Path, string Hash)> Plan(params string[] paths)
        {
            var args = new object[] { paths, "release/", null, null };
            Assert.That(Invoke("TryPlanUpload", args), Is.EqualTo(true));
            return (Dictionary<string, (string Path, string Hash)>)args[2];
        }

        private string Prefix(string endpoint, string bucket) => (string)Invoke("GetUploadStatePrefix", new Uri(endpoint), bucket);

        private List<KeyValuePair<string, (string Path, string Hash)>> Pending(
            Dictionary<string, (string Path, string Hash)> plan, string prefix, Dictionary<string, string> state) =>
            (List<KeyValuePair<string, (string Path, string Hash)>>)Invoke("SelectPendingUploads", plan, prefix, state);

        private object Invoke(string method, params object[] args) =>
            read.DeclaringType.GetMethod(method, BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, args);
    }
}
