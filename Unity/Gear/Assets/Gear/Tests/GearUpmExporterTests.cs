using System;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Gear.Tests
{
    public sealed class GearUpmExporterTests
    {
        private string root;
        private Type exporter;

        [SetUp]
        public void SetUp()
        {
            root = Path.Combine(Path.GetTempPath(), "gear-upm-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            exporter = Assembly.Load("Gear.Editor.Framework").GetType(
                "Gear.EditorTools.Package.GearUpmExporter", throwOnError: true);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }

        [Test]
        public void ExistingUnmarkedDirectory_IsRejectedAndPreserved()
        {
            string target = CreateDirectory("target", "user data");
            LogAssert.Expect(LogType.Error, new Regex("目标目录缺少有效的导出标记"));
            Assert.IsFalse((bool)Invoke("CanPublishTo", target));
            Assert.AreEqual("user data", File.ReadAllText(Path.Combine(target, "content.txt")));
        }

        [Test]
        public void OwnershipMarker_MustMatchPackageName()
        {
            string target = CreateDirectory("target", "old");
            string marker = Path.Combine(target, ".gear-upm-export");
            File.WriteAllText(marker, "another-package");
            LogAssert.Expect(LogType.Error, new Regex("目标目录缺少有效的导出标记"));
            Assert.IsFalse((bool)Invoke("CanPublishTo", target));
            File.WriteAllText(marker, "com.jackeastray.gear");
            Assert.IsTrue((bool)Invoke("CanPublishTo", target));
        }

        [Test]
        public void NewTarget_IsAcceptedButExistingFileIsRejected()
        {
            string target = Path.Combine(root, "target");
            Assert.IsTrue((bool)Invoke("CanPublishTo", target));
            File.WriteAllText(target, "user data");
            Assert.IsFalse((bool)Invoke("CanPublishTo", target));
            Assert.AreEqual("user data", File.ReadAllText(target));
        }

        [Test]
        public void SuccessfulReplacement_KeepsPreviousPackageAsBackup()
        {
            string target = CreateDirectory("target", "old");
            string staging = CreateDirectory("staging", "new");
            string backup = Path.Combine(root, "backup");
            Invoke("PublishStagedPackage", staging, target, backup);
            Assert.AreEqual("new", File.ReadAllText(Path.Combine(target, "content.txt")));
            Assert.AreEqual("old", File.ReadAllText(Path.Combine(backup, "content.txt")));
            Assert.IsFalse(Directory.Exists(staging));
        }

        [Test]
        public void FailedReplacement_RestoresPreviousPackage()
        {
            string target = CreateDirectory("target", "old");
            string backup = Path.Combine(root, "backup");
            var error = Assert.Throws<TargetInvocationException>(() =>
                Invoke("PublishStagedPackage", Path.Combine(root, "missing"), target, backup));
            Assert.IsInstanceOf<IOException>(error.InnerException);
            Assert.AreEqual("old", File.ReadAllText(Path.Combine(target, "content.txt")));
            Assert.IsFalse(Directory.Exists(backup));
        }

        [Test]
        public void PathOverlapCheck_DistinguishesSiblings()
        {
            string source = Path.Combine(root, "gear");
            Assert.IsTrue((bool)Invoke("IsSameOrInside", source, source));
            Assert.IsTrue((bool)Invoke("IsSameOrInside", Path.Combine(source, "child"), source));
            Assert.IsFalse((bool)Invoke("IsSameOrInside", source + "-other", source));
        }

        private string CreateDirectory(string name, string content)
        {
            string path = Path.Combine(root, name);
            Directory.CreateDirectory(path);
            File.WriteAllText(Path.Combine(path, "content.txt"), content);
            return path;
        }

        [Test]
        public void EveryProfile_DeclaresRequiredBuiltInModules()
        {
            Type profileType = exporter.GetNestedType("PackageProfile");
            foreach (object profile in Enum.GetValues(profileType))
            {
                string json = (string)Invoke("BuildPackageJson", profile);
                StringAssert.Contains("\"com.unity.modules.audio\": \"1.0.0\"", json);
                StringAssert.Contains("\"com.unity.modules.animation\": \"1.0.0\"", json);
                StringAssert.Contains("\"com.unity.modules.screencapture\": \"1.0.0\"", json);
                StringAssert.Contains("\"com.unity.modules.unitywebrequesttexture\": \"1.0.0\"", json);
                StringAssert.Contains("\"com.unity.modules.video\": \"1.0.0\"", json);
            }
        }

        [Test]
        public void EveryProfile_ExcludesJoystickPackAndItsFolderMetadata()
        {
            Type profileType = exporter.GetNestedType("PackageProfile");
            foreach (object profile in Enum.GetValues(profileType))
            {
                Assert.IsTrue((bool)Invoke("ShouldExclude", "3rd/Joystick Pack/Scripts/Base/Joystick.cs", profile));
                Assert.IsTrue((bool)Invoke("ShouldExclude", "3rd/Joystick Pack.meta", profile));
            }
        }

        private object Invoke(string name, params object[] arguments)
        {
            MethodInfo method = exporter.GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static);
            Assert.IsNotNull(method, name);
            return method.Invoke(null, arguments);
        }
    }
}
