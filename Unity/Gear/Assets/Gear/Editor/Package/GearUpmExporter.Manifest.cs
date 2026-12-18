namespace Gear.EditorTools.Package
{
    public static partial class GearUpmExporter
    {
        // ---------------------------------------------------------------- 元数据

        private static string BuildPackageJson(PackageProfile profile)
        {
            string cysharpDeps = profile == PackageProfile.RuntimeOpenUpm
                ? @",
    ""com.cysharp.unitask"": ""2.5.11"""
                : string.Empty;

            return @"{
  ""name"": ""__NAME__"",
  ""displayName"": ""Gear"",
  ""version"": ""__VERSION__"",
  ""unity"": ""6000.3"",
  ""description"": ""Unity game framework: pure C# lifecycle, modular systems, four-transport networking, Addressables hot update, SDF shape UI."",
  ""author"": { ""name"": ""Gear"" },
  ""license"": ""Apache-2.0"",
  ""keywords"": [ ""unity"", ""framework"", ""ugui"", ""addressables"", ""unitask"" ],
  ""dependencies"": {
    ""com.unity.addressables"": ""2.9.1"",
    ""com.unity.inputsystem"": ""1.18.0"",
    ""com.unity.modules.audio"": ""1.0.0"",
    ""com.unity.modules.animation"": ""1.0.0"",
    ""com.unity.modules.screencapture"": ""1.0.0"",
    ""com.unity.modules.unitywebrequesttexture"": ""1.0.0"",
    ""com.unity.modules.video"": ""1.0.0"",
    ""com.unity.nuget.newtonsoft-json"": ""3.2.2""__CYSHARP__,
    ""com.unity.ugui"": ""2.0.0"",
    ""com.unity.render-pipelines.universal"": ""17.3.0""
  },
  ""samples"": [
    {
      ""displayName"": ""Hello World"",
      ""description"": ""最小入口：运行时创建一个 uGUI 文本，不依赖场景/预制体。"",
      ""path"": ""Samples~/HelloWorld""
    }
  ]
}
".Replace("__NAME__", PackageName)
 .Replace("__VERSION__", PackageVersion)
 .Replace("__CYSHARP__", cysharpDeps);
        }

    }
}
