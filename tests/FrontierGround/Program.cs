using System.Text.Json;
using FrontierGround;
var root=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../../"));
var masks=JsonSerializer.Deserialize<string[]>(File.ReadAllText(Path.Combine(root,"FrontierGround/assets/stone-masks.json"))).Select(Convert.FromBase64String).ToArray();
const int width=400;var atlas=Enumerable.Range(0,width*1264).Select(i=>0xFF000000u|(uint)i).ToArray();var recoloured=atlas.Select(c=>c^0x00FFFFFFu).ToArray();
for(int style=0;style<7;style++)for(int mask=0;mask<256;mask++)for(int variant=0;variant<24;variant++)
{
 var result=GroundPixels.Compose(atlas,width,style,mask,variant,masks);
 if(style>=2&&mask==255&&result.Any(c=>(c>>24)!=255))throw new Exception("Connected interior has holes");
 if(style==1){var other=GroundPixels.Compose(recoloured,width,style,mask,variant,masks);if(result.Where((c,i)=>(c>>24)!=(other[i]>>24)).Any())throw new Exception("Recolour altered stone opacity");}
 if(mask==255&&(style==2||style==4)){int tile=GroundPixels.PatternTile(style,variant);for(int y=0;y<16;y++)for(int x=0;x<16;x++)if(result[y*16+x]!=atlas[(tile/25*16+y)*width+tile%25*16+x])throw new Exception("Native pattern altered");}
 if(style<2&&!result.SequenceEqual(GroundPixels.Compose(atlas,width,style,mask,variant%3,masks)))throw new Exception("Stone orientation altered");
}
if(Enumerable.Range(2,4).Select(GroundPixels.Family).Distinct().Count()!=1)throw new Exception("Grass families do not connect");
for(int ground=2;ground<7;ground++){
 if(!GroundPixels.TryLayer(ground,-1,1,out int top,out int bottom)||top!=1||bottom!=ground)throw new Exception("Underlay lost");
 if(!GroundPixels.TryLayer(1,-1,ground,out top,out bottom)||top!=1||bottom!=ground)throw new Exception("Reverse layering failed");
 if(GroundPixels.TryLayer(1,ground,1,out _,out _))throw new Exception("Duplicate layering accepted");
}
Console.WriteLine("PASS: 43,008 ground cases, native pixel/orientation preservation, opacity, connections and layer conservation.");

var grassMasks=JsonSerializer.Deserialize<Dictionary<int,string>>(File.ReadAllText(Path.Combine(root,"FrontierGround/assets/visible-grass-masks.json"))).ToDictionary(p=>p.Key,p=>Convert.FromBase64String(p.Value));
var shadowMasks=JsonSerializer.Deserialize<Dictionary<int,string>>(File.ReadAllText(Path.Combine(root,"FrontierGround/assets/native-shadow-masks.json"))).ToDictionary(p=>p.Key,p=>Convert.FromBase64String(p.Value));
var profile=JsonSerializer.Deserialize<int[]>(File.ReadAllText(Path.Combine(root,"FrontierGround/assets/native-shadow-profile.json")));
// New dirt boundary in a solid native grass tile has no original painted shadow to restore.
var current=new GroundCell(175,6,-1,14,0);var north=new GroundCell(175,-1,-1,0,0);
var dirt=GroundPixels.Compose(atlas,width,6,14,0,masks);var bordered=DirtBoundary.Compose(atlas,width,dirt,current,north,masks,grassMasks,shadowMasks,profile);
if(bordered.SequenceEqual(dirt))throw new Exception("New opening in solid native grass has no border shadow");
for(int i=0;i<256;i++)if(dirt[i]==0&&bordered[i]!=0)throw new Exception("Shadow overwrote uncovered map pixels");
// With dirt on both sides, there must be no shadow along the internal seam.
current=new GroundCell(176,6,-1,255,0);north=new GroundCell(176,6,-1,255,0);dirt=GroundPixels.Compose(atlas,width,6,255,0,masks);
if(!DirtBoundary.Compose(atlas,width,dirt,current,north,masks,grassMasks,shadowMasks,profile).SequenceEqual(dirt))throw new Exception("Internal dirt seam received shadow");
// Ordinary flooring above must occlude the native grass, not cast a grass-border shadow.
north=new GroundCell(175,-2,-1,0,0);
if(!DirtBoundary.Compose(atlas,width,dirt,current,north,masks,grassMasks,shadowMasks,profile).SequenceEqual(dirt))throw new Exception("Grass leaked through ordinary flooring");
Console.WriteLine("PASS: new native-grass openings gain shadows, internal dirt seams stay clear, and ordinary floors occlude grass.");
// Exact council regression: old shadow islands in real Frontier cell (100,26), tile 201.
current=new GroundCell(201,6,-1,74,13);north=new GroundCell(175,-1,-1,0,2);dirt=GroundPixels.Compose(atlas,width,6,74,13,masks);
bordered=DirtBoundary.Compose(atlas,width,dirt,current,north,masks,grassMasks,shadowMasks,profile);
for(int y=6;y<=8;y++)if(bordered[y*16+9]!=dirt[y*16+9])throw new Exception("Obsolete native shadow island survived below the new contour");
// Frontier's native island-sheet grass must be recognized only on its known grass tile.
if(GroundPixels.NativeTileId("Maps/spring_island_tilesheet_1.png",305)!=GroundPixels.IslandGrass305||GroundPixels.NativeTileId("other_sheet.png",305)!=-1)throw new Exception("Island grass classification incorrect");
current=new GroundCell(GroundPixels.IslandGrass305,6,-1,14,0);dirt=GroundPixels.Compose(atlas,width,6,14,0,masks);
var island=DirtBoundary.Compose(atlas,width,dirt,current,north,masks,grassMasks,shadowMasks,profile);
var ordinary=DirtBoundary.Compose(atlas,width,dirt,current with {NativeTile=175},north,masks,grassMasks,shadowMasks,profile);
if(!island.SequenceEqual(ordinary))throw new Exception("Island grass opening has incomplete shadow");
Console.WriteLine("PASS: tile201 stale-shadow islands removed and native island-sheet grass matches solid-grass boundary shading.");

var connections=JsonSerializer.Deserialize<Dictionary<int,string>>(File.ReadAllText(Path.Combine(root,"FrontierGround/assets/native-grass-masks.json")));
if(connections.Count!=64||connections.ContainsKey(178)||connections.ContainsKey(252))throw new Exception("Shadow detection changed native grass connection rules");
foreach(var name in new[]{"native-grass-masks.json","visible-grass-masks.json","native-shadow-masks.json"}){
 var data=JsonSerializer.Deserialize<Dictionary<int,string>>(File.ReadAllText(Path.Combine(root,"FrontierGround/assets",name)));
 if(data.Any(p=>p.Key<0||p.Key>=1975||Convert.FromBase64String(p.Value).Length!=256))throw new Exception("Invalid native atlas mask key or size");
}
Console.WriteLine("PASS: native grass connection masks unchanged; broader visibility masks affect shadows only; all atlas keys and mask sizes valid.");
