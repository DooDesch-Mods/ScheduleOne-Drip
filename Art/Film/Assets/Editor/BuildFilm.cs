using UnityEditor;
using UnityEngine;
using System.IO;
using System;

public static class BuildFilm
{
    public static void Build()
    {
        string[] files={"Assets/Film.shader","Assets/Gloss.shader"};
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
