using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Gear.Framework.Runtime.Resources;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Gear.Tests
{
    public class ResourcesSystemCacheTests
    {
        [UnityTest]
        public IEnumerator LoadAsync_ClearFromCallback_DoesNotRestoreCacheEntry()
        {
            var system = new ResourcesSystem();
            var load = system.LoadAsync<GameObject>("Arrow/Arrow", callback: _ => system.ClearAssetsCache());
            while (!load.GetAwaiter().IsCompleted) yield return null;

            Assert.IsNull(load.GetAwaiter().GetResult(), "被清理代次作废的异步加载不应重新登记缓存");
            var table = (Dictionary<string, Object>)typeof(ResourcesSystem)
                .GetField("resourceTable", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(system);
            Assert.IsEmpty(table);
        }
    }
}
