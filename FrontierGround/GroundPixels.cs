using System;
namespace FrontierGround;
// Pure pixel composition, shared by the runtime and the offline QC renderer.
public static class GroundPixels
{
    public const int IslandGrass305=100305;
    public static int NativeTileId(string imageSource,int tileIndex)
    {
        string sheet=System.IO.Path.GetFileNameWithoutExtension(imageSource.Replace('\\','/'));
        if(sheet.EndsWith("_outdoorsTileSheet",StringComparison.OrdinalIgnoreCase))return tileIndex;
        if(sheet.EndsWith("_island_tilesheet_1",StringComparison.OrdinalIgnoreCase)&&tileIndex==305)return IslandGrass305;
        return -1;
    }
    public static int Hash(int x,int y) { unchecked { uint h=(uint)(x*73856093 ^ y*19349663);h^=h>>13;h*=1274126177;return (int)(h&0x7fffffff); } }
    public static bool TryLayer(int existing,int underlay,int incoming,out int top,out int bottom)
    {
        top=existing;bottom=underlay;
        if(incoming==1&&existing>=2&&existing<=6&&underlay<0){top=1;bottom=existing;return true;}
        if(existing==1&&underlay<0&&incoming>=2&&incoming<=6){bottom=incoming;return true;}
        return false;
    }
    public static int Family(int style)=>style<2||style==6?0:1;
    // Whole native ground cells: 151 is the flower patch; 254-256 and 325 are native grass details.
    public static int PatternTile(int style,int variant)
    {
        if(style<2)return new[]{598,599,623}[variant%3];
        if(style==6)return new[]{176,226,227}[variant%3];
        if(style<4)return variant%8==0?151:175;
        return new[]{175,151,254,175,255,151,256,325}[variant%8];
    }
    public static uint[] Compose(uint[] atlas,int width,int style,int mask,int variant,byte[][] stoneMasks)
    {
        var result=new uint[256];
        int tile=PatternTile(style,variant);
        for(int y=0;y<16;y++)for(int x=0;x<16;x++)
        {
            // Native artwork has directional lighting: never rotate or mirror it.
            int sx=x,sy=y;
            uint color=atlas[(tile/25*16+sy)*width+tile%25*16+sx];
            bool stone=style<2&&stoneMasks[variant%3][sy*16+sx]!=0;
            if(style==1){result[y*16+x]=stone?color:0;continue;}
            if(style==0&&!stone)color=atlas[(176/25*16+y)*width+176%25*16+x];
            // A several-pixel fringe, rounded convex corners, and diagonal concave corners.
            // Connected edges are never trimmed, so adjacent cells have no transparent seams.
            int left=1+Hash(y/3,7)%3,right=1+Hash(y/3,19)%3;
            int top=1+Hash(x/3,29)%3,bottom=1+Hash(x/3,41)%3;
            bool cut=((mask&8)==0&&x<left)||((mask&2)==0&&x>=16-right)||((mask&1)==0&&y<top)||((mask&4)==0&&y>=16-bottom);
            if((mask&9)==0&&x+y<8)cut=true;
            if((mask&3)==0&&15-x+y<8)cut=true;
            if((mask&6)==0&&30-x-y<8)cut=true;
            if((mask&12)==0&&x+15-y<8)cut=true;
            if((mask&9)==9&&(mask&32)==0&&x+y<5)cut=true;
            if((mask&3)==3&&(mask&16)==0&&15-x+y<5)cut=true;
            if((mask&6)==6&&(mask&64)==0&&30-x-y<5)cut=true;
            if((mask&12)==12&&(mask&128)==0&&x+15-y<5)cut=true;
            if(cut&&!stone)continue;
            if(style>=2 && style<=5 && style%2==1)color=Shade(color,0.76f);
            result[y*16+x]=color;
        }
        return result;
    }
    private static uint Shade(uint c,float m)=>((uint)Math.Min(255,(c&255)*m))|((uint)Math.Min(255,((c>>8)&255)*m)<<8)|((uint)Math.Min(255,((c>>16)&255)*m)<<16)|(c&0xFF000000);
}
