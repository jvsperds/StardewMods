using System.Drawing;
using System.Drawing.Imaging;
using System.IO.Compression;
using System.Reflection;
using System.Text.Json;
using System.Xml.Linq;
using FrontierGround;

if(args.Length<3)throw new Exception("Usage: <SVE-source-root> <installed-Mods> <output-folder>");
string source=Path.GetFullPath(args[0]),mods=Path.GetFullPath(args[1]),output=Path.GetFullPath(args[2]);Directory.CreateDirectory(output);
string root=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../../")),game=Directory.GetParent(mods)!.FullName;
Dictionary<int,byte[]> Masks(string name)=>JsonSerializer.Deserialize<Dictionary<int,string>>(File.ReadAllText(Path.Combine(root,"FrontierGround/assets",name)))!.ToDictionary(p=>p.Key,p=>Convert.FromBase64String(p.Value));
var grass=Masks("native-grass-masks.json");var visible=Masks("visible-grass-masks.json");var shadows=Masks("native-shadow-masks.json");
var stone=JsonSerializer.Deserialize<string[]>(File.ReadAllText(Path.Combine(root,"FrontierGround/assets/stone-masks.json")))!.Select(Convert.FromBase64String).ToArray();
var profile=JsonSerializer.Deserialize<int[]>(File.ReadAllText(Path.Combine(root,"FrontierGround/assets/native-shadow-profile.json")))!;
uint Pack(Color c)=>(uint)(c.R|c.G<<8|c.B<<16|c.A<<24);Color Unpack(uint c)=>Color.FromArgb((int)(c>>24),(int)(c&255),(int)(c>>8&255),(int)(c>>16&255));
uint[] Pixels(Bitmap b){var p=new uint[b.Width*b.Height];for(int y=0;y<b.Height;y++)for(int x=0;x<b.Width;x++)p[y*b.Width+x]=Pack(b.GetPixel(x,y));return p;}
Bitmap BitmapFrom(uint[] p,int w,int h){var b=new Bitmap(w,h);for(int y=0;y<h;y++)for(int x=0;x<w;x++)b.SetPixel(x,y,Unpack(p[y*w+x]));return b;}
Bitmap Xnb(string path)
{
 byte[] bytes=File.ReadAllBytes(path);using var stream=new MemoryStream(bytes);stream.Position=(bytes[5]&0xc0)!=0?14:10;Stream decoded=stream;
 if((bytes[5]&0x80)!=0){var assembly=Assembly.LoadFrom(Path.Combine(game,"MonoGame.Framework.dll"));var type=assembly.GetType("MonoGame.Framework.Utilities.LzxDecoderStream")!;decoded=(Stream)Activator.CreateInstance(type,BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic,null,[stream,BitConverter.ToInt32(bytes,10),bytes.Length-14],null)!;}
 else if((bytes[5]&0x40)!=0)throw new Exception("Unsupported LZ4 texture "+path);
 using var reader=new BinaryReader(decoded);int readers=reader.Read7BitEncodedInt();for(int i=0;i<readers;i++){reader.ReadString();reader.ReadInt32();}reader.Read7BitEncodedInt();reader.Read7BitEncodedInt();if(reader.ReadInt32()!=0)throw new Exception("Expected color texture");int w=reader.ReadInt32(),h=reader.ReadInt32();reader.ReadInt32();if(reader.ReadInt32()!=w*h*4)throw new Exception("Unexpected texture length");return BitmapFrom(Enumerable.Range(0,w*h).Select(_=>reader.ReadUInt32()).ToArray(),w,h);
}
var pngs=Directory.EnumerateFiles(Path.Combine(source,"Stardew Valley Expanded","[CP] Stardew Valley Expanded","assets"),"*.png",SearchOption.AllDirectories).Concat(Directory.EnumerateFiles(Path.Combine(source,"Frontier Farm"),"*.png",SearchOption.AllDirectories)).GroupBy(Path.GetFileName,StringComparer.OrdinalIgnoreCase).ToDictionary(g=>g.Key!,g=>g.First(),StringComparer.OrdinalIgnoreCase);
Bitmap Load(string file)
{
 string earthy=Path.Combine(mods,"[CP] DaisyNiko's Earthy Recolour","assets","Maps",file);if(File.Exists(earthy))return new Bitmap(earthy);
 if(pngs.TryGetValue(file,out var path))return new Bitmap(path);
 string vanilla=Path.Combine(game,"Content","Maps",Path.GetFileNameWithoutExtension(file)+".xnb");if(File.Exists(vanilla))return Xnb(vanilla);
 throw new Exception("Missing tilesheet "+file);
}
using var outdoors=Load("spring_outdoorsTileSheet.png");var atlas=Pixels(outdoors);
var report=new List<object>();
foreach(bool sandbox in new[]{false,true})
{
 string layout=sandbox?"sandbox":"standard";var map=XDocument.Load(Path.Combine(source,"Frontier Farm","[CP] Frontier Farm","Assets","Maps",sandbox?"FrontierFarm_Sandbox.tmx":"FrontierFarm.tmx")).Root!;
 int width=(int)map.Attribute("width")!,height=(int)map.Attribute("height")!;
 uint[] Decode(XElement data){if((string)data.Attribute("encoding")=="csv")return data.Value.Split(',',StringSplitOptions.RemoveEmptyEntries).Select(uint.Parse).ToArray();byte[] b=Convert.FromBase64String(data.Value);using var memory=new MemoryStream(b);Stream stream=(string)data.Attribute("compression") switch{"zlib"=>new ZLibStream(memory,CompressionMode.Decompress),"gzip"=>new GZipStream(memory,CompressionMode.Decompress),_=>memory};using var result=new MemoryStream();stream.CopyTo(result);byte[] raw=result.ToArray();return Enumerable.Range(0,raw.Length/4).Select(i=>BitConverter.ToUInt32(raw,i*4)).ToArray();}
 var sheets=map.Elements("tileset").Select(t=>(First:(uint)t.Attribute("firstgid")!,Name:(string)t.Attribute("name")!,Columns:(int)t.Attribute("columns")!,File:Path.GetFileName((string)t.Element("image")!.Attribute("source")!))).ToList();
 var loaded=new Dictionary<string,Bitmap>();
 var layers=map.Elements("layer").Where(l=>((string)l.Attribute("name")!).StartsWith("Back")).Select(l=>(Name:(string)l.Attribute("name")!,Tiles:Decode(l.Element("data")!))).ToList();
 var back=layers.First(l=>l.Name=="Back").Tiles;
 int Native(int x,int y){if(x<0||y<0||x>=width||y>=height)return -1;uint gid=back[y*width+x]&0x0fffffff;if(gid==0)return -1;var s=sheets.Last(s=>s.First<=gid);return GroundPixels.NativeTileId(s.File,(int)(gid-s.First));}
 int Family(int tile)=>tile is 598 or 599 or 623 or 176 or 226 or 227?0:grass.ContainsKey(tile)?1:-1;
 var fixtures=new Dictionary<(int X,int Y),int>();
 // Put test openings directly into actual solid native grass near the screenshot's farmhouse area.
 var candidates=Enumerable.Range(21,10).SelectMany(y=>Enumerable.Range(101,19).Select(x=>(X:x,Y:y))).Where(t=>Native(t.X,t.Y)==175&&Family(Native(t.X,t.Y-1))==1).OrderBy(t=>Math.Abs(t.X-108)+Math.Abs(t.Y-25)).ToList();
 foreach(var island in new[]{(X:103,Y:25),(X:115,Y:25)}){if(Native(island.X,island.Y)!=GroundPixels.IslandGrass305)throw new Exception("Island grass fixture missing");fixtures[island]=6;}
 var center=candidates.First();for(int dy=0;dy<2;dy++)for(int dx=0;dx<3;dx++)fixtures[(center.X+dx,center.Y+dy)]=6;
 // Paint dirt over existing shadow-bearing native borders too (regression for 1.3.3).
 foreach(var cell in Enumerable.Range(24,10).SelectMany(y=>Enumerable.Range(99,24).Select(x=>(X:x,Y:y))).Where(t=>shadows.ContainsKey(Native(t.X,t.Y))).Take(10))fixtures[cell]=6;
 if(Native(100,26)!=201)throw new Exception("Required stale-shadow regression map cell changed: (100,26) must be native tile201");fixtures[(100,26)]=6;
 // Gemini follow-up cases, each on further free solid-grass cells below native grass:
 // Stone over Dirt (style 0), placed grass directly above placed dirt (2 over 6), and open paving (style 1).
 var free=candidates.Where(c=>!Enumerable.Range(-1,3).Any(dy=>Enumerable.Range(-1,3).Any(dx=>fixtures.ContainsKey((c.X+dx,c.Y+dy))))).ToList();
 (int X,int Y) Take(){var c=free.First();free.RemoveAll(o=>Math.Abs(o.X-c.X)<=2&&Math.Abs(o.Y-c.Y)<=2);return c;}
 var stoneAt=Take();fixtures[stoneAt]=0;fixtures[(stoneAt.X+1,stoneAt.Y)]=0;
 var joinAt=Take();fixtures[joinAt]=2;fixtures[(joinAt.X,joinAt.Y+1)]=6;
 var pavingAt=Take();fixtures[pavingAt]=1;fixtures[(pavingAt.X+1,pavingAt.Y)]=1;
 int Connection(int x,int y,int style){bool Same(int nx,int ny)=>fixtures.TryGetValue((nx,ny),out int other)?GroundPixels.Family(other)==GroundPixels.Family(style):Family(Native(nx,ny))==GroundPixels.Family(style);return (Same(x,y-1)?1:0)|(Same(x+1,y)?2:0)|(Same(x,y+1)?4:0)|(Same(x-1,y)?8:0)|(Same(x+1,y-1)?16:0)|(Same(x-1,y-1)?32:0)|(Same(x+1,y+1)?64:0)|(Same(x-1,y+1)?128:0);}
 GroundCell Snapshot(int x,int y){int style=fixtures.GetValueOrDefault((x,y),-1);return new(Native(x,y),style,-1,style>=0?Connection(x,y,style):0,GroundPixels.Hash(x,y)%24);}
 using var ground=new Bitmap(width*16,height*16);using(var g=Graphics.FromImage(ground)){g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;g.PixelOffsetMode=System.Drawing.Drawing2D.PixelOffsetMode.Half;foreach(var layer in layers)for(int i=0;i<layer.Tiles.Length;i++){if(i%width<98||i%width>=128||i/width<19||i/width>=36)continue;uint raw=layer.Tiles[i],gid=raw&0x0fffffff;if(gid==0)continue;var sheet=sheets.Last(s=>s.First<=gid);if(!loaded.TryGetValue(sheet.File,out var sheetImage)){sheetImage=Load(sheet.File);loaded[sheet.File]=sheetImage;}int tile=(int)(gid-sheet.First);var rect=new Rectangle(tile%sheet.Columns*16,tile/sheet.Columns*16,16,16);if(rect.Bottom>sheetImage.Height)throw new Exception("Tile outside atlas");using var image=sheetImage.Clone(rect,PixelFormat.Format32bppArgb);if((raw&0x20000000)!=0)image.RotateFlip(RotateFlipType.Rotate90FlipX);if((raw&0x80000000)!=0)image.RotateFlip(RotateFlipType.RotateNoneFlipX);if((raw&0x40000000)!=0)image.RotateFlip(RotateFlipType.RotateNoneFlipY);g.DrawImage(image,new Rectangle(i%width*16,i/width*16,16,16),new Rectangle(0,0,16,16),GraphicsUnit.Pixel);}}
 int changed=0,shadowPixels=0;var categories=new Dictionary<int,int>();using var before=(Bitmap)ground.Clone();using var after=(Bitmap)ground.Clone();
 foreach(var f in fixtures)
 {
  var current=Snapshot(f.Key.X,f.Key.Y);var north=Snapshot(f.Key.X,f.Key.Y-1);var dirt=GroundPixels.Compose(atlas,outdoors.Width,f.Value,current.Connections,current.Variant,stone);
  // "before" is the last installed behaviour: plain dirt restored only native painted shadows; other styles had no boundary work.
  var old=(uint[])dirt.Clone();if(f.Value==6&&shadows.TryGetValue(current.NativeTile,out var original))for(int p=0;p<256;p++)if(original[p]!=0)old[p]=atlas[(current.NativeTile/25*16+p/16)*outdoors.Width+current.NativeTile%25*16+p%16];
  // "after" uses exactly the composition the mod draws.
  var corrected=f.Value is 0 or 6?DirtBoundary.ComposeCell(atlas,outdoors.Width,current,north,stone,visible,shadows,profile)
   :f.Value is >=2 and <=5?DirtBoundary.GrassContact(atlas,outdoors.Width,dirt,current.Variant,profile,current.NativeTile,visible):dirt;
  // Placed grass over native grass must not paint contact shadow over the grass its fringe reveals.
  if(f.Value is >=2 and <=5)for(int p=0;p<256;p++)if(dirt[p]==0&&corrected[p]!=0&&DirtBoundary.NativeGrassAt(current.NativeTile,p,visible))throw new Exception($"Grass contact shadow drawn over native grass at {f.Key}");
  if(f.Value==0){int tile=GroundPixels.PatternTile(0,current.Variant);for(int p=0;p<256;p++)if(stone[current.Variant%3][p]!=0&&corrected[p]!=atlas[(tile/25*16+p/16)*outdoors.Width+tile%25*16+p%16])throw new Exception($"Stone over Dirt lost stone pixels at {f.Key}");}
  if(f.Value==1&&corrected.Count(c=>(c>>24)==0)==0)throw new Exception($"Open paving hides the native ground at {f.Key}");
  categories[f.Value]=categories.GetValueOrDefault(f.Value)+(old.SequenceEqual(corrected)?0:1);
  if(f.Key.X==100&&f.Key.Y==26){Console.WriteLine($"Regression cell: {current}; north: {north}");for(int row=6;row<=8;row++)if(corrected[row*16+9]!=dirt[row*16+9])throw new Exception("Stale painted shadow fragment at 100,26 column9");}
  if(!old.SequenceEqual(corrected))changed++;shadowPixels+=corrected.Where((v,p)=>v!=dirt[p]).Count();
  foreach(var image in new[]{(Target:before,Pixels:old),(Target:after,Pixels:corrected)}){using var tile=BitmapFrom(image.Pixels,16,16);using var g=Graphics.FromImage(image.Target);g.DrawImage(tile,new Rectangle(f.Key.X*16,f.Key.Y*16,16,16),new Rectangle(0,0,16,16),GraphicsUnit.Pixel);}
 }
 if(changed==0||shadowPixels==0)throw new Exception("Actual-map shadow regression fixture did not exercise the fix: "+layout);
 // Stone over Dirt and placed grass must both visibly gain boundary shading on the real map.
 if(categories.GetValueOrDefault(0)==0)throw new Exception($"Stone over Dirt gained no boundary shading: {layout}");
 {var below=(joinAt.X,joinAt.Y+1);var cell=Snapshot(below.Item1,below.Item2);var plain=GroundPixels.Compose(atlas,outdoors.Width,6,cell.Connections,cell.Variant,stone);
  var placedAbove=DirtBoundary.ComposeCell(atlas,outdoors.Width,cell,Snapshot(joinAt.X,joinAt.Y),stone,visible,shadows,profile);
  if(placedAbove.SequenceEqual(plain))throw new Exception($"Dirt below placed grass gained no shaded edge: {layout}");
  // Placed grass over native grass must look exactly like the native grass itself to the dirt below.
  var nativeAbove=DirtBoundary.ComposeCell(atlas,outdoors.Width,cell,Snapshot(joinAt.X,joinAt.Y) with {Style=-1,Connections=0},stone,visible,shadows,profile);
  if(!placedAbove.SequenceEqual(nativeAbove))throw new Exception($"Dirt edge below placed grass differs from the edge below native grass: {layout}");}
 var crop=new Rectangle(98*16,19*16,30*16,17*16);
 foreach(var panel in new[]{(Name:"native",Image:ground),(Name:"before",Image:before),(Name:"after",Image:after)}){using var cropped=panel.Image.Clone(crop,PixelFormat.Format32bppArgb);cropped.Save(Path.Combine(output,$"{layout}-{panel.Name}.png"),ImageFormat.Png);}
 report.Add(new{Layout=layout,MapFile=sandbox?"FrontierFarm_Sandbox.tmx":"FrontierFarm.tmx",Crop="x98..127,y19..35",FixtureCenter=new{center.X,center.Y},Fixtures=fixtures.Select(f=>new{f.Key.X,f.Key.Y,Style=f.Value}),ChangedCells=changed,ShadowPixels=shadowPixels,ChangedByStyle=categories.ToDictionary(p=>p.Key.ToString(),p=>p.Value),Cases=new{StoneOverDirt=new{stoneAt.X,stoneAt.Y},GrassAboveDirt=new{joinAt.X,joinAt.Y},OpenPaving=new{pavingAt.X,pavingAt.Y}},Note="Actual map Back layers and Earthy spring atlas; explicit test placements, not a saved-game screenshot. Buildings, fences and shaders omitted."});
 foreach(var image in loaded.Values)image.Dispose();Console.WriteLine($"PASS {layout}: {changed} corrected cells, {shadowPixels} shadow pixels, {fixtures.Count} actual-map fixtures");
}
File.WriteAllText(Path.Combine(output,"report.json"),JsonSerializer.Serialize(report,new JsonSerializerOptions{WriteIndented=true}));


