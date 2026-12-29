using System;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

internal static class PhotoReader{
    internal static BitmapSource Read(string path,int maxEdge){
        if(!SceneAsset.SoundFile(path,SceneProfile.PhotoLimit))throw new InvalidDataException("缺少背景图片。");
        using(var input=File.OpenRead(path)){
            var decoder=new JpegBitmapDecoder(input,BitmapCreateOptions.PreservePixelFormat|BitmapCreateOptions.IgnoreColorProfile,BitmapCacheOption.OnDemand);
            var f=decoder.Frames[0];int w=f.PixelWidth,h=f.PixelHeight;
            if(w<8||h<8||w>3840||h>3840||w*h>3840*2160)throw new InvalidDataException("背景图片尺寸异常。");
            input.Position=0;
            var bmp=new BitmapImage();
            bmp.BeginInit();bmp.StreamSource=input;bmp.CreateOptions=BitmapCreateOptions.IgnoreColorProfile;
            bmp.CacheOption=BitmapCacheOption.OnLoad;
            if(maxEdge>0&&Math.Max(w,h)>maxEdge){
                if(w>=h)bmp.DecodePixelWidth=maxEdge;else bmp.DecodePixelHeight=maxEdge;
            }
            bmp.EndInit();bmp.Freeze();return bmp;
        }
    }
}
