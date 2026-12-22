using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Rendering;
using UnityEngine.Rendering;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using System.IO;
using System;

// This project has no pipeline asset, so the packages strip every variant of a pipeline shader. The game picks the
// variants, so all of them are kept.
class RememberVariants : IPreprocessShaders
{
    public static ShaderCompilerData[] All;
    public int callbackOrder => int.MinValue;
    public void OnProcessShader(Shader shader, ShaderSnippetData snippet, IList<ShaderCompilerData> data) => All=data.ToArray();
}

class KeepVariants : IPreprocessShaders
{
    public int callbackOrder => int.MaxValue;
    public void OnProcessShader(Shader shader, ShaderSnippetData snippet, IList<ShaderCompilerData> data)
    {
        data.Clear();
        foreach(var variant in RememberVariants.All) data.Add(variant);
    }
}

public static class BuildFilm
{
    public static void Build()
    {
        string[] files={"Assets/Film.shader","Assets/Paint.shader"};
        foreach(var file in files)
        {
            var shader=AssetDatabase.LoadAssetAtPath<Shader>(file);
            if(!shader) throw new Exception(file+" missing");
            if(!ShaderUtil.ShaderHasError(shader)) continue;
            foreach(var m in ShaderUtil.GetShaderMessages(shader)) Debug.LogError($"{m.line}: {m.message}");
            throw new Exception(file+" import failed");
        }
        Directory.CreateDirectory("Output");
        var build=new AssetBundleBuild { assetBundleName="dripfilm",assetNames=files };
        if(!BuildPipeline.BuildAssetBundles("Output",new[]{build},BuildAssetBundleOptions.ChunkBasedCompression|BuildAssetBundleOptions.StrictMode, BuildTarget.StandaloneWindows64))
            throw new Exception("Film bundle failed");
        File.Copy("Output/dripfilm","../dripfilm",true);
    }
}
