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
 if(style<2){int tile=GroundPixels.PatternTile(style,variant);for(int p=0;p<256;p++)if(masks[variant%3][p]!=0&&result[p]!=atlas[(tile/25*16+p/16)*width+tile%25*16+p%16])throw new Exception("Native stone artwork was altered");}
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
// Stone over Dirt goes through the dirt boundary too: it must keep every native stone pixel and gain the grass shadow around them.
north=new GroundCell(175,-1,-1,0,0);int stonesKept=0,stoneShaded=0;
for(int variant=0;variant<24;variant++)foreach(int mask in new[]{14,74,255})
{
 var stoneCell=new GroundCell(175,0,-1,mask,variant);
 var composed=DirtBoundary.ComposeCell(atlas,width,stoneCell,north,masks,grassMasks,shadowMasks,profile);
 var plain=GroundPixels.Compose(atlas,width,0,mask,variant,masks);int tile=GroundPixels.PatternTile(0,variant);
 for(int p=0;p<256;p++)if(masks[variant%3][p]!=0){if(composed[p]!=atlas[(tile/25*16+p/16)*width+tile%25*16+p%16])throw new Exception($"Stone over Dirt lost a native stone pixel (variant {variant}, mask {mask})");stonesKept++;}
 if(mask==14)stoneShaded+=composed.Where((c,p)=>c!=plain[p]).Count();
 if(DirtBoundary.ComposeCell(atlas,width,stoneCell with {Style=6},north,masks,grassMasks,shadowMasks,profile).SequenceEqual(composed))throw new Exception("Stone over Dirt rendered as plain dirt");
}
if(stoneShaded==0)throw new Exception("Stone over Dirt below native grass gained no border shadow");
try{DirtBoundary.ComposeCell(atlas,width,new GroundCell(175,2,-1,255,0),north,masks,grassMasks,shadowMasks,profile);throw new Exception("Grass accepted by dirt boundary");}catch(ArgumentException){}
// Placed grass with a trimmed bottom fringe: shade exposed dirt, never exposed native grass.
var trimmed=GroundPixels.Compose(atlas,width,2,11,0,masks);
if(!trimmed.Any(c=>c==0))throw new Exception("Fixture grass has no trimmed fringe");
if(!DirtBoundary.GrassContact(atlas,width,trimmed,0,profile,175,grassMasks).SequenceEqual(trimmed))throw new Exception("Grass contact shadow painted over native grass");
if(!DirtBoundary.GrassContact(atlas,width,trimmed,0,profile,GroundPixels.IslandGrass305,grassMasks).SequenceEqual(trimmed))throw new Exception("Grass contact shadow painted over native island grass");
if(DirtBoundary.GrassContact(atlas,width,trimmed,0,profile,176,grassMasks).SequenceEqual(trimmed))throw new Exception("Grass over native dirt gained no contact shadow");
if(!DirtBoundary.GrassContact(atlas,width,trimmed,0,profile,-1,grassMasks).SequenceEqual(trimmed))throw new Exception("Grass over unrecognized ground (outdoorsTileSheet2) was shaded");
// Placed grass on native dirt above placed dirt: the dirt closes its top trim (no bright gap); over native grass it keeps its natural edge.
var dirtBelow=new GroundCell(176,6,-1,14,0);var plainBelow=GroundPixels.Compose(atlas,width,6,14,0,masks);
int TopFilled(uint[] px)=>Enumerable.Range(0,64).Count(p=>plainBelow[p]==0&&px[p]!=0);
var onDirt=DirtBoundary.ComposeCell(atlas,width,dirtBelow,new GroundCell(176,2,-1,11,0),masks,grassMasks,shadowMasks,profile);
var onGrass=DirtBoundary.ComposeCell(atlas,width,dirtBelow with {NativeTile=175},new GroundCell(175,2,-1,11,0),masks,grassMasks,shadowMasks,profile);
if(TopFilled(onDirt)==0)throw new Exception("Gap left between placed grass on native dirt and the dirt below");
if(TopFilled(onGrass)!=0)throw new Exception("Dirt below placed grass over native grass gained a straight filled band");
// Council round 2 (Gemini): the gap fill must keep side fringes and corner cuts, for every outline and variant.
int fills=0;
foreach(int nativeBelow in new[]{175,176})for(int m=0;m<256;m++)for(int v=0;v<24;v++)foreach(int ground in new[]{0,6})
{
 var cell=new GroundCell(nativeBelow,ground,-1,m,v);var plain=GroundPixels.Compose(atlas,width,ground,m,v,masks);
 var composed=DirtBoundary.ComposeCell(atlas,width,cell,new GroundCell(176,2,-1,11,0),masks,grassMasks,shadowMasks,profile);
 for(int p=0;p<256;p++)if(plain[p]==0&&composed[p]!=0)
 {
  int px=p%16,py=p/16;fills++;
  if((m&1)!=0||py>=GroundPixels.Fringe(px,v,2)||GroundPixels.Trimmed(m,v,px,py,includeTop:false))throw new Exception($"Gap fill escaped the top fringe at ({px},{py}), mask {m}, variant {v}, style {ground}");
 }
}
if(fills==0)throw new Exception("Gap fill never ran");
// Open paving layered over Frontier Dirt draws its dirt underlay without throwing.
var layered=new GroundCell(175,1,6,14,5);var asDirt=new GroundCell(175,6,-1,14,5);
if(!DirtBoundary.ComposeCell(atlas,width,layered,north,masks,grassMasks,shadowMasks,profile).SequenceEqual(DirtBoundary.ComposeCell(atlas,width,asDirt,north,masks,grassMasks,shadowMasks,profile)))throw new Exception("Paving over dirt underlay differs from plain dirt");
Console.WriteLine($"PASS: gap fill restores only top-fringe pixels ({fills} across 24,576 outlines) and open paving over dirt composes its underlay.");
Console.WriteLine("PASS: placed-grass contact shadow shades revealed dirt only, never revealed native or island grass.");
Console.WriteLine($"PASS: dirt closes the gap under grass on native dirt ({TopFilled(onDirt)} px) and keeps its natural edge under grass on native grass.");
Console.WriteLine($"PASS: Stone over Dirt keeps {stonesKept} native stone pixels across 24 variants and gains {stoneShaded} border-shadow pixels below grass.");

var connections=JsonSerializer.Deserialize<Dictionary<int,string>>(File.ReadAllText(Path.Combine(root,"FrontierGround/assets/native-grass-masks.json")));
if(connections.Count!=64||connections.ContainsKey(178)||connections.ContainsKey(252))throw new Exception("Shadow detection changed native grass connection rules");
foreach(var name in new[]{"native-grass-masks.json","visible-grass-masks.json","native-shadow-masks.json"}){
 var data=JsonSerializer.Deserialize<Dictionary<int,string>>(File.ReadAllText(Path.Combine(root,"FrontierGround/assets",name)));
 if(data.Any(p=>p.Key<0||p.Key>=1975||Convert.FromBase64String(p.Value).Length!=256))throw new Exception("Invalid native atlas mask key or size");
}
Console.WriteLine("PASS: native grass connection masks unchanged; broader visibility masks affect shadows only; all atlas keys and mask sizes valid.");

