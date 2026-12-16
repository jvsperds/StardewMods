using System;
using System.Collections.Generic;
namespace FrontierGround;

public readonly record struct GroundCell(int NativeTile,int Style,int Underlay,int Connections,int Variant);

/// <summary>Restores native border pixels and creates missing borders when dirt cuts a new opening in grass.</summary>
public static class DirtBoundary
{
    /// <summary>Whether the map's own tile shows grass at this pixel.</summary>
    public static bool NativeGrassAt(int nativeTile,int pixel,Dictionary<int,byte[]> grassMasks)
        =>nativeTile==GroundPixels.IslandGrass305||grassMasks!=null&&grassMasks.TryGetValue(nativeTile,out var mask)&&mask[pixel]!=0;
    /// <summary>Shades the ground exposed under placed grass's trimmed fringe. Where the map itself
    /// shows grass there, the fringe reveals more grass, so no shadow is drawn over it.</summary>
    public static uint[] GrassContact(uint[] atlas,int width,uint[] grass,int variant,int[] profile,int nativeTile=-1,Dictionary<int,byte[]> grassMasks=null)
    {
        var output=(uint[])grass.Clone();
        // Unrecognized ground (e.g. Frontier's outdoorsTileSheet2 grass borders) may be grass: show it unshaded.
        if(nativeTile<0)return output;
        for(int y=1;y<16;y++)for(int x=0;x<16;x++)
        {
            int p=y*16+x;if(grass[p]!=0||NativeGrassAt(nativeTile,p,grassMasks))continue;
            for(int d=1;d<=3&&y-d>=0;d++)if((grass[(y-d)*16+x]>>24)==255)
            {uint shade=GroundPixels.Shadow(atlas,width,profile,d,x,variant);if(shade!=0)output[p]=shade;break;}
        }
        return output;
    }
    /// <summary>The finished pixels for a dirt-backed cell (Stone over Dirt or Frontier Dirt), shared by the mod, tests and map QC.</summary>
    public static uint[] ComposeCell(uint[] atlas,int width,GroundCell current,GroundCell north,
        byte[][] stoneMasks,Dictionary<int,byte[]> grassMasks,Dictionary<int,byte[]> shadowMasks,int[] shadowProfile)
    {
        // Open paving over Frontier Dirt draws its dirt underlay here; the paving is drawn on top separately.
        if(current.Style==1)current=current with {Style=current.Underlay,Underlay=-1};
        if(current.Style!=0&&current.Style!=6)throw new ArgumentException("Only dirt-backed styles (0, 6) use the dirt boundary.",nameof(current));
        var baseCell=GroundPixels.Compose(atlas,width,current.Style,current.Connections,current.Variant,stoneMasks);
        return Compose(atlas,width,baseCell,current,north,stoneMasks,grassMasks,shadowMasks,shadowProfile);
    }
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
        var currentCoverage=output;var northCoverage=Coverage(north);
        bool Grass(int x,int y)
        {
            var cell=y<0?north:current;var coverage=y<0?northCoverage:currentCoverage;int py=y<0?y+16:y;
            if(py<0||py>=16)return false;
            int style=cell.Style==1?cell.Underlay:cell.Style;
            // Open paving's stones occlude grass even when its gaps expose a grass underlay.
            if(cell.Style==1&&stoneMasks[cell.Variant%3][py*16+x]!=0)return false;
            if(coverage!=null&&(coverage[py*16+x]>>24)!=0)return style>=2&&style<=5;
            // An ordinary floor has no Frontier style and must not expose native grass beneath it.
            if(style==-2)return false;
            return NativeGrassAt(cell.NativeTile,py*16+x,grassMasks);
        }
        shadowMasks.TryGetValue(current.NativeTile,out var nativeShadow);
        grassMasks.TryGetValue(current.NativeTile,out var originalGrass);
        int northGround=north.Style==1?north.Underlay:north.Style;
        // Complement the placed grass's fringe: dirt fills its own top trim instead
        // of leaving a second bright strip below the grass tile's contact shadow.
        if(northGround>=2&&northGround<=5)
        {
            int baseTile=current.Style==0?176:GroundPixels.PatternTile(6,current.Variant);
            for(int x=0;x<16;x++)
            {
                // Only close a real gap: the grass's trimmed fringe reveals bare ground right above
                // this cell. If it reveals more (native) grass, the dirt keeps its natural edge.
                if(Grass(x,-1))continue;
                bool joins=false;for(int dy=2;dy<=4;dy++)if(Grass(x,-dy)){joins=true;break;}
                if(!joins||(current.Connections&1)!=0)continue;
                // Restore only what the top fringe trimmed; side fringes and corner cuts keep the cell's outline.
                for(int y=0;y<GroundPixels.Fringe(x,current.Variant,2);y++)
                    if(output[y*16+x]==0&&!GroundPixels.Trimmed(current.Connections,current.Variant,x,y,includeTop:false))
                        output[y*16+x]=atlas[(baseTile/25*16+y)*width+baseTile%25*16+x];
            }
        }
        for(int y=0;y<16;y++)for(int x=0;x<16;x++)
        {
            int p=y*16+x;if((output[p]>>24)==0)continue;
            if(current.Style==0&&stoneMasks[current.Variant%3][p]!=0)continue;
            int distance=0;for(int dy=1;dy<=6;dy++)if(Grass(x,y-dy)){distance=dy;break;}
            if(distance==0)continue;
            // Restore a painted shadow only if the closest original grass contour
            // still exists. A newly exposed contour must use its own short profile.
            int originalDistance=0;
            if(originalGrass!=null)for(int dy=1;dy<=6&&y-dy>=0;dy++)
                if(originalGrass[(y-dy)*16+x]!=0){originalDistance=dy;break;}
            if(nativeShadow!=null&&nativeShadow[p]!=0&&originalDistance>0&&Grass(x,y-originalDistance))
                output[p]=atlas[(current.NativeTile/25*16+y)*width+current.NativeTile%25*16+x];
            else {uint shade=GroundPixels.Shadow(atlas,width,shadowProfile,distance,x,current.Variant);if(shade!=0)output[p]=shade;}
        }
        return output;
    }
}

