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
