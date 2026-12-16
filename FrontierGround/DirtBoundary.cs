using System;
using System.Collections.Generic;
namespace FrontierGround;

public readonly record struct GroundCell(int NativeTile,int Style,int Underlay,int Connections,int Variant);

/// <summary>Restores native border pixels and creates missing borders when dirt cuts a new opening in grass.</summary>
public static class DirtBoundary
{
    public static uint[] Compose(uint[] atlas,int width,uint[] dirt,GroundCell current,GroundCell north,
        byte[][] stoneMasks,Dictionary<int,byte[]> grassMasks,Dictionary<int,byte[]> shadowMasks,int[] shadowProfile)
    {
        var output=(uint[])dirt.Clone();
        uint[] Coverage(GroundCell cell)
        {
            int style=cell.Style==1?cell.Underlay:cell.Style;
            if(style<0)return null;
            return GroundPixels.Compose(atlas,width,style,cell.Connections,cell.Variant,stoneMasks);
        }
        var currentCoverage=Coverage(current);var northCoverage=Coverage(north);
        bool Grass(int x,int y)
        {
            var cell=y<0?north:current;var coverage=y<0?northCoverage:currentCoverage;int py=y<0?y+16:y;
            if(py<0||py>=16)return false;
            int style=cell.Style==1?cell.Underlay:cell.Style;
            if(coverage!=null&&(coverage[py*16+x]>>24)!=0)return style>=2&&style<=5;
            // An ordinary floor has no Frontier style and must not expose native grass beneath it.
            if(style==-2)return false;
            return cell.NativeTile==GroundPixels.IslandGrass305 || grassMasks.TryGetValue(cell.NativeTile,out var mask)&&mask[py*16+x]!=0;
        }
        shadowMasks.TryGetValue(current.NativeTile,out var nativeShadow);
        grassMasks.TryGetValue(current.NativeTile,out var originalGrass);
        for(int y=0;y<16;y++)for(int x=0;x<16;x++)
        {
            int p=y*16+x;if((dirt[p]>>24)==0)continue;
            int distance=0;for(int dy=1;dy<=6;dy++)if(Grass(x,y-dy)){distance=dy;break;}
            if(distance==0)continue;
            // Restore a painted shadow only if the closest original grass contour
            // still exists. A newly exposed contour must use its own short profile.
            int originalDistance=0;
            if(originalGrass!=null)for(int dy=1;dy<=6&&y-dy>=0;dy++)
                if(originalGrass[(y-dy)*16+x]!=0){originalDistance=dy;break;}
            if(nativeShadow!=null&&nativeShadow[p]!=0&&originalDistance>0&&Grass(x,y-originalDistance))
                output[p]=atlas[(current.NativeTile/25*16+y)*width+current.NativeTile%25*16+x];
            else if(distance<=shadowProfile.Length)
            {
                int source=shadowProfile[distance-1];output[p]=atlas[source/400*width+source%400];
            }
        }
        return output;
    }
}

