using System;
using System.IO;
using System.Xml;

namespace DunGlow.Wallpaper {
// Both the settings app and its player resolve the Store entry independently.
// Neither obtains the application path from a launch argument or from a window.
internal static class WallProgram {
    const string Family="OpenAI.Codex_2p2nqsd0c76g0",App=Family+"!App";
    internal static string Registered(){
        var info=Windows.ApplicationModel.AppInfo.GetFromAppUserModelId(App);
        if(info==null||info.AppUserModelId!=App)return null;
        var package=info.Package;
        if(package==null||package.Id.FamilyName!=Family||
           package.SignatureKind!=Windows.ApplicationModel.PackageSignatureKind.Store||
           package.IsDevelopmentMode||!package.Status.VerifyIsOK())return null;
        var path=package.InstalledPath;
        if(String.IsNullOrEmpty(path)||!Path.IsPathRooted(path)||path.StartsWith(@"\\")||
           !String.Equals(Path.GetFileName(path),package.Id.FullName,StringComparison.OrdinalIgnoreCase))return null;
        var reader=new XmlReaderSettings{XmlResolver=null,DtdProcessing=DtdProcessing.Prohibit,MaxCharactersInDocument=4194304};
        using(var manifest=XmlReader.Create(Path.Combine(path,"AppxManifest.xml"),reader)){
            while(manifest.Read()){
                if(manifest.NodeType!=XmlNodeType.Element||manifest.LocalName!="Application"||manifest.GetAttribute("Id")!="App")continue;
                var exe=(manifest.GetAttribute("Executable")??"").Replace('/','\\');
                if(manifest.GetAttribute("EntryPoint")!="Windows.FullTrustApplication"||
                    (!String.Equals(exe,@"app\ChatGPT.exe",StringComparison.OrdinalIgnoreCase)&&
                     !String.Equals(exe,@"app\Codex.exe",StringComparison.OrdinalIgnoreCase)))return null;
                var file=new FileInfo(Path.Combine(path,exe));
                if(!file.Exists||file.Length<=0||(file.Attributes&(FileAttributes.Directory|FileAttributes.ReparsePoint))!=0||
                   (File.GetAttributes(file.DirectoryName)&FileAttributes.ReparsePoint)!=0)return null;
                return file.FullName;
            }
        }
        return null;
    }
}
}
