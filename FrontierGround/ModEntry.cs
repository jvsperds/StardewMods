using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using HarmonyLib;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;
using StardewValley.GameData.Objects;
using StardewValley.GameData.FloorsAndPaths;
using StardewValley.TerrainFeatures;

namespace FrontierGround;
public sealed class ModEntry : Mod
{
    internal const string Prefix="Jasper.FrontierGround_";
    internal static ModEntry Instance;
    private readonly Dictionary<string,Texture2D> textures=new();
    private readonly Dictionary<string,(uint[] Pixels,int Width)> atlases=new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<xTile.Tiles.TileSheet,int> sheetKinds=new();
    private byte[][] stoneMasks;
    private int[] shadowProfile;
    private readonly Dictionary<(string Season,GroundCell Current,GroundCell North),Texture2D> dirtTextures=new();

    private Dictionary<int,byte[]> nativeGrass;
    private Dictionary<int,byte[]> nativeShadows;
    private Dictionary<int,byte[]> visibleGrass;
    private const string Underlay="Jasper.FrontierGround/Underlay";
    internal static readonly string[] Names={"Stone over Dirt","Open Stone Paving","Green Groundcover","Dark Green Groundcover","Meadow Groundcover","Dark Meadow Groundcover","Frontier Dirt"};
    public override void Entry(IModHelper helper)
    {
        Instance=this;
        visibleGrass=new Dictionary<int,byte[]>();foreach(var entry in helper.Data.ReadJsonFile<Dictionary<int,string>>("assets/visible-grass-masks.json"))visibleGrass[entry.Key]=Convert.FromBase64String(entry.Value);
        shadowProfile=helper.Data.ReadJsonFile<int[]>("assets/native-shadow-profile.json");
        nativeShadows=new Dictionary<int,byte[]>();foreach(var entry in helper.Data.ReadJsonFile<Dictionary<int,string>>("assets/native-shadow-masks.json"))nativeShadows[entry.Key]=Convert.FromBase64String(entry.Value);

        nativeGrass=new Dictionary<int,byte[]>();foreach(var entry in helper.Data.ReadJsonFile<Dictionary<int,string>>("assets/native-grass-masks.json"))nativeGrass[entry.Key]=Convert.FromBase64String(entry.Value);
        stoneMasks=Array.ConvertAll(helper.Data.ReadJsonFile<string[]>("assets/stone-masks.json"),Convert.FromBase64String);
        helper.Events.Input.ButtonPressed+=LayerPlacement;
        helper.Events.Content.AssetRequested+=Assets;
        helper.Events.GameLoop.SaveLoaded+=(_,_)=>Recipes();
        helper.Events.GameLoop.DayStarted+=(_,_)=>Recipes();
        helper.Events.GameLoop.ReturnedToTitle+=(_,_)=>{ClearTextures();sheetKinds.Clear();};
        helper.Events.Content.AssetsInvalidated+=(_,e)=> { foreach(var name in e.NamesWithoutLocale) if(name.Name.StartsWith("Maps/",StringComparison.OrdinalIgnoreCase)&&name.Name.EndsWith("_outdoorsTileSheet",StringComparison.OrdinalIgnoreCase)&&atlases.ContainsKey(name.Name.Substring(5).Split('_')[0])){ClearTextures();Helper.GameContent.InvalidateCache(n=>n.Name.StartsWith("Mods/Jasper.FrontierGround/Icon_"));break;} };
        var harmony=new Harmony(ModManifest.UniqueID);
        harmony.Patch(AccessTools.Method(typeof(Flooring),"draw"),prefix:new HarmonyMethod(typeof(ModEntry),nameof(Draw)));
        harmony.Patch(AccessTools.Method(typeof(Flooring),"performToolAction"),postfix:new HarmonyMethod(typeof(ModEntry),nameof(RefundUnderlay)));
    }
    private void ClearTextures()
    {
        foreach(var texture in textures.Values)texture.Dispose();textures.Clear();
        foreach(var texture in dirtTextures.Values)texture.Dispose();dirtTextures.Clear();atlases.Clear();
    }
    private void Recipes(){for(int i=0;i<Names.Length;i++)Game1.player.craftingRecipes.TryAdd(Prefix+i,0);}
    private void Assets(object sender,AssetRequestedEventArgs e)
    {
        const string iconPrefix="Mods/Jasper.FrontierGround/Icon_";
        if(e.NameWithoutLocale.Name.StartsWith(iconPrefix)&&int.TryParse(e.NameWithoutLocale.Name.Substring(iconPrefix.Length),out int icon)&&icon>=0&&icon<Names.Length)
            e.LoadFrom(()=>{var original=Texture("spring",icon,255,0);var pixels=new uint[256];original.GetData(pixels);var copy=new Texture2D(Game1.graphics.GraphicsDevice,16,16);copy.SetData(pixels);return copy;},AssetLoadPriority.Medium);
        if(e.NameWithoutLocale.IsEquivalentTo("Data/Objects")) e.Edit(asset=>{
            var data=asset.AsDictionary<string,ObjectData>().Data;
            for(int i=0;i<Names.Length;i++)data[Prefix+i]=new ObjectData{Name=Names[i],DisplayName=Names[i],Description=i==6?"Decorative dirt. Connects to dirt and stone paving.":i<2?"Frontier stone paving. Connects to matching placed paving.":"Decorative groundcover. Connects to matching tiles; does not feed animals.",Type="Crafting",Category=-24,Price=1,Texture="Mods/Jasper.FrontierGround/Icon_"+i,SpriteIndex=0};
        });
        if(e.NameWithoutLocale.IsEquivalentTo("Data/FloorsAndPaths"))e.Edit(asset=>{
            var data=asset.AsDictionary<string,FloorPathData>().Data;
            for(int i=0;i<Names.Length;i++)data[Prefix+i]=new FloorPathData{Id=Prefix+i,ItemId=Prefix+i,Texture="Maps/spring_outdoorsTileSheet",PlacementSound="stoneStep",FootstepSound=i<2?"stoneStep":"grassyStep",RemovalSound="woodyHit",FarmSpeedBuff=0};
        });
        if(e.NameWithoutLocale.IsEquivalentTo("Data/CraftingRecipes"))e.Edit(asset=>{
            var data=asset.AsDictionary<string,string>().Data;
            for(int i=0;i<Names.Length;i++)data[Prefix+i]=$"{(i<2||i==6?"390 1":"771 1")}/Field/{Prefix+i} 4/false/null/{Names[i]}";
        });
    }
    private static int Style(string id)=>id!=null&&id.StartsWith(Prefix)&&int.TryParse(id.Substring(Prefix.Length),out int value)&&value>=0&&value<Names.Length?value:-1;
    private static int GroundStyle(Flooring floor)
    {
        if(Style(floor.whichFloor.Value)==1&&floor.modData.TryGetValue(Underlay,out string ground))return Style(ground);
        return Style(floor.whichFloor.Value);
    }
    private void LayerPlacement(object sender,StardewModdingAPI.Events.ButtonPressedEventArgs e)
    {
        if(!Context.IsWorldReady||Game1.activeClickableMenu!=null||Game1.eventUp||Game1.player.UsingTool)return;
        if(e.Button!=SButton.MouseRight&&e.Button!=SButton.ControllerA)return;
        var item=Game1.player.ActiveObject;if(item==null)return;
        int style=Style(item.ItemId);if(style<0)return;
        var tile=e.Cursor.GrabTile;var location=Game1.player.currentLocation;
        if(Vector2.Distance(Game1.player.Tile,tile)>2||location.objects.ContainsKey(tile)||location.getBuildingAt(tile)!=null)return;
        if(!location.terrainFeatures.TryGetValue(tile,out var feature)||feature is not Flooring floor)return;
        int existing=Style(floor.whichFloor.Value);
        int underlay=floor.modData.TryGetValue(Underlay,out var oldGround)?Style(oldGround):-1;
        if(!GroundPixels.TryLayer(existing,underlay,style,out int top,out int bottom))return;
        floor.modData[Underlay]=Prefix+bottom;floor.whichFloor.Value=Prefix+top;
        Game1.player.reduceActiveItemByOne();Helper.Input.Suppress(e.Button);location.playSound("stoneStep");
    }
    public static void RefundUnderlay(Flooring __instance,bool __result,StardewValley.Tool t,int damage,Vector2 tileLocation)
    {
        if(!__result||!__instance.modData.TryGetValue(Underlay,out string ground)||Style(ground)<2)return;
        var location=__instance.Location??Game1.currentLocation;
        location.debris.Add(new Debris(ItemRegistry.Create("(O)"+ground),tileLocation*64+new Vector2(32,32)));
        __instance.modData.Remove(Underlay);
    }
    // Read the live map: sandbox switches and Content Patcher replacements need no coordinate table.
    private static int NativeTile(GameLocation location,int x,int y)
    {
        var layer=location.Map?.GetLayer("Back");if(layer==null||x<0||y<0||x>=layer.LayerWidth||y>=layer.LayerHeight)return -1;
        var tile=layer.Tiles[x,y];
        if(tile==null)return -1;
        if(!Instance.sheetKinds.TryGetValue(tile.TileSheet,out int kind))
        {
            kind=GroundPixels.NativeTileId(tile.TileSheet.ImageSource,0)==0?0:GroundPixels.NativeTileId(tile.TileSheet.ImageSource,305)==GroundPixels.IslandGrass305?1:-1;
            Instance.sheetKinds[tile.TileSheet]=kind;
        }
        return kind==0?tile.TileIndex:kind==1&&tile.TileIndex==305?GroundPixels.IslandGrass305:-1;
    }
    private static int NativeFamily(int index)
    {
        if(index==598||index==599||index==623)return 0;
        if(Instance.nativeGrass.ContainsKey(index))return 1;
        if(index==176||index==226||index==227)return 0;        return -1;
    }
    private (uint[] Pixels,int Width) EnsureAtlas(string season)
    {
        if(!atlases.TryGetValue(season,out var source))
        {
            var atlas=Game1.content.Load<Texture2D>($"Maps/{season}_outdoorsTileSheet");var pixels=new uint[atlas.Width*atlas.Height];atlas.GetData(pixels);
            source=(pixels,atlas.Width);atlases[season]=source;
        }
        return source;
    }
    private Texture2D Texture(string season,int style,int mask,int variant,int nativeTile=-1)
    {
        bool grass=style>=2&&style<=5;
        // Grass contact shading depends on whether the map shows grass beneath the trimmed fringe.
        string key=grass?$"{season}:{style}:{mask}:{variant}:{nativeTile}":$"{season}:{style}:{mask}:{variant}";
        if(textures.TryGetValue(key,out var texture))return texture;
        var source=EnsureAtlas(season);
        var result=GroundPixels.Compose(source.Pixels,source.Width,style,mask,variant,stoneMasks);
        if(grass)result=DirtBoundary.GrassContact(source.Pixels,source.Width,result,variant,shadowProfile,nativeTile,visibleGrass);
        texture=new Texture2D(Game1.graphics.GraphicsDevice,16,16);texture.SetData(result);textures[key]=texture;return texture;
    }
    private static int Connections(GameLocation location,int x,int y,int style)
    {
        int family=GroundPixels.Family(style);
        bool Same(int nx,int ny)
        {
            if(location.terrainFeatures.TryGetValue(new Vector2(nx,ny),out var f)&&f is Flooring floor)
            {
                int other=style==1?Style(floor.whichFloor.Value):GroundStyle(floor);
                return other>=0&&GroundPixels.Family(other)==family;
            }
            return NativeFamily(NativeTile(location,nx,ny))==family;
        }
        return (Same(x,y-1)?1:0)|(Same(x+1,y)?2:0)|(Same(x,y+1)?4:0)|(Same(x-1,y)?8:0)|(Same(x+1,y-1)?16:0)|(Same(x-1,y-1)?32:0)|(Same(x+1,y+1)?64:0)|(Same(x-1,y+1)?128:0);
    }
    private static GroundCell Snapshot(GameLocation location,int x,int y,int? knownMask=null)
    {
        int style=-1,underlay=-1,mask=0;
        if(location.terrainFeatures.TryGetValue(new Vector2(x,y),out var terrain)&&terrain is Flooring floor)
        {
            style=Style(floor.whichFloor.Value);if(style<0)style=-2;
            if(floor.modData.TryGetValue(Underlay,out string value))underlay=Style(value);
            int ground=style==1?underlay:style;if(ground>=0)mask=knownMask??Connections(location,x,y,ground);
        }
        return new GroundCell(NativeTile(location,x,y),style,underlay,mask,style>=0?GroundPixels.Hash(x,y)%24:0);
    }
    private Texture2D DirtTexture(string season,GroundCell current,GroundCell north)
    {
        var key=(season,current,north);if(dirtTextures.TryGetValue(key,out var texture))return texture;
        var source=EnsureAtlas(season);
        var pixels=DirtBoundary.ComposeCell(source.Pixels,source.Width,current,north,stoneMasks,visibleGrass,nativeShadows,shadowProfile);
        texture=new Texture2D(Game1.graphics.GraphicsDevice,16,16);texture.SetData(pixels);dirtTextures[key]=texture;return texture;
    }
    private static void BlendNativeEdge(SpriteBatch batch,GameLocation location,int x,int y,int style,int direction)
    {
        if(location.terrainFeatures.ContainsKey(new Vector2(x,y)))return;
        int index=NativeTile(location,x,y);
        if(NativeFamily(index)!=GroundPixels.Family(style)||!Instance.nativeGrass.TryGetValue(index,out var shape))return;
        // No map mutation: replace only the painted border facing the placed grass.
        string season=location.GetSeason().ToString().ToLowerInvariant();
        string key=$"native:{season}:{index}:{style}:{direction}";
        if(!Instance.textures.TryGetValue(key,out var texture))
        {
            var atlas=Instance.EnsureAtlas(season);var full=GroundPixels.Compose(atlas.Pixels,atlas.Width,style,255,0,Instance.stoneMasks);var pixels=new uint[256];
            for(int py=0;py<16;py++)for(int px=0;px<16;px++)
            {
                bool band=direction==1?py<9:direction==2?px>6:direction==4?py>6:px<9;
                bool reachesGrass=false;
                for(int scan=0;scan<16;scan++)if(shape[direction==1||direction==4?scan*16+px:py*16+scan]!=0){reachesGrass=true;break;}
                if(band&&reachesGrass)pixels[py*16+px]=full[py*16+px];
            }
            texture=new Texture2D(Game1.graphics.GraphicsDevice,16,16);texture.SetData(pixels);Instance.textures[key]=texture;
        }
        batch.Draw(texture,Game1.GlobalToLocal(new Vector2(x*64,y*64)),null,Color.White,0,Vector2.Zero,4,SpriteEffects.None,1E-09f);
    }    private static void DrawStyle(SpriteBatch batch,GameLocation location,int x,int y,int style)
    {
        int mask=Connections(location,x,y,style);
        if(style>=2&&style<=5){BlendNativeEdge(batch,location,x,y-1,style,4);BlendNativeEdge(batch,location,x+1,y,style,8);BlendNativeEdge(batch,location,x,y+1,style,1);BlendNativeEdge(batch,location,x-1,y,style,2);}
        string season=location.GetSeason().ToString().ToLowerInvariant();
        var texture=style==0||style==6?Instance.DirtTexture(season,Snapshot(location,x,y,mask),Snapshot(location,x,y-1)):Instance.Texture(season,style,mask,style>=0?GroundPixels.Hash(x,y)%24:0,NativeTile(location,x,y));
        batch.Draw(texture,Game1.GlobalToLocal(new Vector2(x*64,y*64)),null,Color.White,0,Vector2.Zero,4,SpriteEffects.None,1E-09f);
    }
    public static bool Draw(Flooring __instance,SpriteBatch spriteBatch)
    {
        int style=Style(__instance.whichFloor.Value);if(style<0)return true;
        var location=__instance.Location;if(location==null)return false;
        int x=(int)__instance.Tile.X,y=(int)__instance.Tile.Y;
        if(style==1&&__instance.modData.TryGetValue(Underlay,out string ground)&&Style(ground)>=2)DrawStyle(spriteBatch,location,x,y,Style(ground));
        DrawStyle(spriteBatch,location,x,y,style);

        return false;
    }
}


