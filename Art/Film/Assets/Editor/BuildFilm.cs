using UnityEditor;
using UnityEngine;
using System.IO;
using System;

public static class BuildFilm
{
    public static void Build()
    {
        const string file="Assets/Film.shader";
        var shader=AssetDatabase.LoadAssetAtPath<Shader>(file);
        if(!shader) throw new Exception("Film shader missing");
        if(ShaderUtil.ShaderHasError(shader))
        {
            foreach(var m in ShaderUtil.GetShaderMessages(shader)) Debug.LogError($"{m.line}: {m.message}");
            throw new Exception("Film shader import failed");
        }
        Directory.CreateDirectory("Output");
        var build=new AssetBundleBuild { assetBundleName="dripfilm",assetNames=new[]{file} };
        if(!BuildPipeline.BuildAssetBundles("Output",new[]{build},BuildAssetBundleOptions.ChunkBasedCompression|BuildAssetBundleOptions.StrictMode, BuildTarget.StandaloneWindows64))
            throw new Exception("Film bundle failed");
        File.Copy("Output/dripfilm","../dripfilm",true);
    }
}
