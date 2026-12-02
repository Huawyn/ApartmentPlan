using System;
using System.Collections.Generic;
using System.Linq;

namespace ApartmentPlan {
internal static class VillaBlockAlleys {
 const double Epsilon=1e-6;
 static double Dot(Point a,Point b)=>SiteFrame.Dot(a,b);

 // All narrow-phase tests in a sweep compare a polygon to an axis-aligned rectangle.
 // Most grid parcels and street ribbons can be resolved by four interval comparisons.
 sealed class Footprint {
  internal Point[] Points;
  internal double Left,Bottom,Right,Top;
  readonly bool rectangle;
  internal Footprint(Point[] points){
   Points=points;Left=points.Min(p=>p.X);Right=points.Max(p=>p.X);
   Bottom=points.Min(p=>p.Y);Top=points.Max(p=>p.Y);
   rectangle=points.Length==4&&points.All(p=>
    (Math.Abs(p.X-Left)<1e-9||Math.Abs(p.X-Right)<1e-9)&&
    (Math.Abs(p.Y-Bottom)<1e-9||Math.Abs(p.Y-Top)<1e-9));
  }
  internal bool Hits(double left,double bottom,double right,double top){
   if(Right<=left+Epsilon||right<=Left+Epsilon||Top<=bottom+Epsilon||top<=Bottom+Epsilon)return false;
   if(rectangle)return true;
   return VillaGeometry.Overlap(Points,Box(left,bottom,right,top));
  }
 }
 static Point[] Box(double l,double b,double r,double t)=>new[]{new Point(l,b),new Point(r,b),new Point(r,t),new Point(l,t)};
 sealed class Street {internal Point A,B;internal int Road;internal double Half;internal Footprint Shape;}
 sealed class Cut {internal double X,Slope;internal Street Street;}
 sealed class Slot {internal double X;internal int Sign;internal int[] Lost;}
 sealed class Row {internal List<Slot> Lots=new List<Slot>();internal HashSet<int> Lost=new HashSet<int>();}
 sealed class Choice {
  internal Point A,B,Axis,Normal;
  internal int Gain,LostCount;
  internal double Length;
  internal List<Slot> Slots;
  internal HashSet<int> Lost;
  internal Asset Asset;
  internal double Y,Pitch;
 }
 internal static void Add(Plan plan,List<Point> site,List<PlanRoute> roads,List<List<Point>> reserved,List<Asset> assets,LayoutOptions options,List<ConstructionEdge> graph){
  if(options.ParkingAisle<=0)return;
  var homes=plan.Parcels.Where(h=>h.Kind==0).ToList();
  var faces=VillaRoadRules.Faces(plan,graph,false);
  if(homes.Count>=options.VillaMaxBuildings)return;
  var blocks=faces.Select(face=>face.Select(plan.Local).ToArray()).ToList();
  // The site closes the search region when nearby streets do not form a closed
  // centreline loop. Proposed roads still need two real street connections.
  blocks.Add(site.ToArray());
  var addedLots=new HashSet<Parcel>();
  var junctions=graph.SelectMany(e=>new[]{e.A,e.B}).GroupBy(ConstructionGraph.RoundedNode)
   .Where(g=>g.Count()!=2).Select(g=>plan.Local(g.First())).ToArray();
  // Sweep parallel to real boundary edges, independent of world orientation.
  var axes=new List<Point>();
  for(int i=0;i<site.Count;i++){
   var axis=VillaGeometry.Unit(site[(i+1)%site.Count]-site[i]);
   if(axis.Length>.9&&!axes.Any(t=>Math.Abs(Dot(t,axis))>.9999))axes.Add(axis);
  }
  var sizes=assets.GroupBy(a=>(a.Width,a.Depth)).Select(g=>g.First()).ToArray();
  var references=roads.Select(r=>StraightRuns(r.Points.Select(plan.Local))).ToArray();
  // Long segments can set the direction inside an oblique site whose boundary
  // does not follow the street grid. Short bend samples cannot add sweep axes.
  foreach(var road in references)for(int i=1;i<road.Count;i++){
   var segment=road[i]-road[i-1];
   if(segment.Length<32)continue;
   var normal=VillaGeometry.Unit(new Point(-segment.Y,segment.X));
   if(!axes.Any(t=>Math.Abs(Dot(t,normal))>.9999))axes.Add(normal);
  }
  // Road geometry is immutable during this solve. Project it once per direction
  // and reuse it as each independently enclosed block is visited.
  var frames=axes.Select(axis=>{
   var normal=new Point(-axis.Y,axis.X);
   Point Project(Point p)=>new Point(Dot(p,axis),Dot(p,normal));
   var streets=new List<Street>();
   for(int id=0;id<roads.Count;id++){
    var points=references[id];double half=roads[id].Width/2;
    for(int i=1;i<points.Count;i++){
     var a=Project(points[i-1]);var b=Project(points[i]);var d=VillaGeometry.Unit(b-a);
     if(d.Length<.5)continue;
     var offset=new Point(-d.Y,d.X)*half;
     streets.Add(new Street{A=a,B=b,Road=id,Half=half,Shape=new Footprint(new[]{a-offset,b-offset,b+offset,a+offset})});
    }
   }
   return new {Axis=axis,Normal=normal,Streets=streets,Site=site.Select(Project).ToArray(),
    Zones=reserved.Select(z=>z.Select(Project).ToArray()).ToArray(),Nodes=junctions.Select(Project).ToList()};
  }).ToArray();
  for(int blockIndex=0;blockIndex<blocks.Count;blockIndex++){
   var face=blocks[blockIndex];
   var boundedFaces=blockIndex<faces.Count?Array.Empty<Point[]>():blocks.Take(faces.Count).ToArray();
   // At most four successful additions per region. Each pass rechecks the full
   // road width and newly placed lots before making another change.
   for(int pass=0;pass<4;pass++){
    options.Cancellation.ThrowIfCancellationRequested();
    Choice best=null;
   foreach(var frame in frames){
    var axis=frame.Axis;var normal=frame.Normal;
    Point Project(Point p)=>new Point(Dot(p,axis),Dot(p,normal));
    var block=face.Select(Project).ToArray();
    var covered=boundedFaces.Select(b=>b.Select(Project).ToArray()).ToArray();
    double left=block.Min(q=>q.X),right=block.Max(q=>q.X),bottom=block.Min(q=>q.Y),top=block.Max(q=>q.Y);
    double pad=options.ParkingAisle/2+1;
    var obstacles=frame.Streets.Where(s=>s.Shape.Right>=left-pad&&s.Shape.Left<=right+pad&&s.Shape.Top>=bottom-pad&&s.Shape.Bottom<=top+pad).ToList();
    var lots=homes.Select(h=>new Footprint(Envelope(h).Select(Project).ToArray())).ToArray();
    var fixedLots=homes.Select(h=>addedLots.Contains(h)||Math.Abs(Dot(h.PlacementForward.Value,normal))>.94).ToArray();
    foreach(var asset in sizes)
     Search(frame.Site,block,covered,obstacles,lots,fixedLots,frame.Zones,frame.Nodes,asset,axis,normal,options,homes.Count,ref best);
   }
   if(best==null)break;
   var old=best.Lost.Select(i=>homes[i]).ToArray();
   foreach(var h in old){homes.Remove(h);plan.Parcels.Remove(h);}
   plan.ConstructionRoutes.Add(new PlanRoute{Use="aisle",Width=options.ParkingAisle,Points=new List<Point>{best.A,best.B}});
   foreach(var frame in frames){
    var a=new Point(Dot(best.A,frame.Axis),Dot(best.A,frame.Normal));
    var b=new Point(Dot(best.B,frame.Axis),Dot(best.B,frame.Normal));
    var d=VillaGeometry.Unit(b-a);var offset=new Point(-d.Y,d.X)*(options.ParkingAisle/2);
    frame.Nodes.Add(a);frame.Nodes.Add(b);
    frame.Streets.Add(new Street{A=a,B=b,Road=-1,Half=options.ParkingAisle/2,Shape=new Footprint(new[]{a-offset,b-offset,b+offset,a+offset})});
   }
   foreach(var slot in best.Slots){
    var a=best.Asset;
    var center=best.Axis*(slot.X+best.Pitch/2)+best.Normal*(best.Y+slot.Sign*(options.ParkingAisle/2+a.Depth/2));
    var forward=best.Normal*(-slot.Sign);
    double envelopeDepth=Math.Max(a.Depth,VillaLayout.Span(a.Depth,a.GeometryDepth,options));
    var outline=VillaGeometry.Box(center-forward*((envelopeDepth-a.Depth)/2),forward,best.Pitch,envelopeDepth);
    var parcel=new Parcel{Kind=0,AssetId=a.Id,Homes=a.Homes,W=a.Width,D=a.Depth,X=center.X-a.Width/2,Y=center.Y-a.Depth/2,
     PlacementForward=forward,PlacementOutline=outline,CompactBounds=VillaGeometry.Bounds(outline)};
    homes.Add(parcel);addedLots.Add(parcel);plan.Parcels.Add(parcel);
   }
   if(homes.Count>=options.VillaMaxBuildings)return;
   }
  }
 }
 // Mesh packing can use a smaller placement outline. A new road must still clear
 // the complete registered lot, including any additional configured spacing.
 static Point[] Envelope(Parcel lot){
  var c=new Point(lot.X+lot.W/2,lot.Y+lot.D/2);
  var f=lot.PlacementForward.Value;var side=new Point(f.Y,-f.X);
  double w=lot.W,d=lot.D;
  foreach(var v in lot.PlacementOutline){w=Math.Max(w,2*Math.Abs(Dot(v-c,side)));d=Math.Max(d,2*Math.Abs(Dot(v-c,f)));}
  return VillaGeometry.Box(c,f,w,d);
 }
 // Retain bends and collapse adjacent, collinear road samples before repeated intersection tests.
 static List<Point> StraightRuns(IEnumerable<Point> input){
  var result=new List<Point>();
  foreach(var p in input){
   int n=result.Count;
   if(n>0&&(p-result[n-1]).Length<1e-7)continue;
   if(n>=2&&(VillaGeometry.Nearest(result[n-1],result[n-2],p)-result[n-1]).Length<1e-8)result[n-1]=p;
   else result.Add(p);
  }
  return result;
 }
 static bool ClearZones(Point[] rect,Point[][] zones){
  // Zones may be concave; test containment and proper crossings in both directions.
  foreach(var zone in zones){
   if(zone.Any(p=>Layout.Inside(p,rect))||rect.Any(p=>Layout.Inside(p,zone)))return false;
   for(int i=0;i<4;i++)for(int j=0;j<zone.Length;j++){
    var a=rect[i];var b=rect[(i+1)%4];var c=zone[j];var d=zone[(j+1)%zone.Length];
    if(Layout.Cross(b-a,c-a)*Layout.Cross(b-a,d-a)<-1e-8&&Layout.Cross(d-c,a-c)*Layout.Cross(d-c,b-c)<-1e-8)return false;
   }
  }
  return true;
 }
 static void Search(Point[] site,Point[] block,Point[][] covered,List<Street> streets,Footprint[] lots,bool[] fixedLots,Point[][] zones,List<Point> nodes,Asset asset,Point axis,Point normal,LayoutOptions o,int count,ref Choice best){
  double half=o.ParkingAisle/2,depth=Math.Max(asset.Depth,VillaLayout.Span(asset.Depth,asset.GeometryDepth,o)),pitch=Math.Max(asset.Width,VillaLayout.Span(asset.Width,asset.GeometryWidth,o));
  double xmin=site.Min(p=>p.X),xmax=site.Max(p=>p.X),ymin=site.Min(p=>p.Y),ymax=site.Max(p=>p.Y);
  double lo=Math.Max(ymin,block.Min(p=>p.Y)),hi=Math.Min(ymax,block.Max(p=>p.Y));
  if(hi-lo<depth+half*2||pitch<1)return;
  var offsets=new SortedSet<double>();
  void Offer(double y){if(y>lo&&y<hi)offsets.Add(Math.Round(y,6));}
  double first=ymin+depth+half;
  first+=2*Math.Max(0,Math.Ceiling((lo-first)/2));
  for(double y=first;y<=Math.Min(hi,ymax-depth-half)+.01;y+=2)Offer(y);
  for(int i=0;i<lots.Length;i++)if(fixedLots[i]){
   Offer(lots[i].Bottom-half);Offer(lots[i].Top+half);Offer(lots[i].Bottom-depth-half);Offer(lots[i].Top+depth+half);
  }
  bool rectangular=site.Length==4&&site.All(p=>Math.Abs(p.X-xmin)<1e-7||Math.Abs(p.X-xmax)<1e-7)
   &&site.All(p=>Math.Abs(p.Y-ymin)<1e-7||Math.Abs(p.Y-ymax)<1e-7);
  bool Fits(double l,double b,double r,double t){
   if(l<xmin-Epsilon||r>xmax+Epsilon||b<ymin-Epsilon||t>ymax+Epsilon)return false;
   if(rectangular&&zones.Length==0)return true;
   var rect=Box(l,b,r,t);return (rectangular||VillaGeometry.Inside(rect,site))&&ClearZones(rect,zones);
  }
  foreach(double y in offsets){
   o.Cancellation.ThrowIfCancellationRequested();
   var cuts=new List<Cut>();
   foreach(var s in streets){
    if(s.Road<0)continue;
    var delta=s.B-s.A;
    if(Math.Abs(delta.Y)<1e-7||y<Math.Min(s.A.Y,s.B.Y)-Epsilon||y>Math.Max(s.A.Y,s.B.Y)+Epsilon)continue;
    double slope=delta.X/delta.Y;
    if(Math.Abs(delta.Y)/delta.Length<.7)continue;
    double x=s.A.X+(y-s.A.Y)*slope;
    if(nodes.Any(q=>(q-new Point(x,y)).Length<s.Half+half))continue;
    if(!cuts.Any(c=>c.Street.Road==s.Road&&Math.Abs(c.X-x)<Epsilon))cuts.Add(new Cut{X=x,Street=s,Slope=slope});
   }
   cuts.Sort((a,b)=>a.X.CompareTo(b.X));
   for(int c=1;c<cuts.Count;c++){
    var left=cuts[c-1];var right=cuts[c];double l=left.X,r=right.X,len=r-l;
    var midpoint=new Point((l+r)/2,y);
    if(left.Street.Road==right.Street.Road||len<Math.Max(24,pitch)||!Layout.Inside(midpoint,block)||
       covered.Any(region=>Layout.Inside(midpoint,region)))continue;
    // Only the approaches inside the receiving road's width plus its verge may leave the site.
    double Entry(Cut cut)=>(cut.Street.Half+4)*Math.Sqrt(1+cut.Slope*cut.Slope)-half*Math.Abs(cut.Slope);
    double coreLeft=l+Entry(left),coreRight=r-Entry(right);
    if(coreRight<=coreLeft||!Fits(coreLeft,y-half,coreRight,y+half)||!ClearZones(Box(l,y-half,r,y+half),zones))continue;
    if(streets.Any(s=>s.Shape.Hits(l,y-half,r,y+half)&&
       (s.Road!=left.Street.Road&&s.Road!=right.Street.Road||s.Shape.Hits(coreLeft,y-half,coreRight,y+half))))continue;
    var losses=new HashSet<int>();
    for(int i=0;i<lots.Length;i++)if(lots[i].Hits(l,y-half,r,y+half))losses.Add(i);
    if(losses.Any(i=>fixedLots[i]))continue;
    if(Math.Floor((len+Epsilon)/pitch)*o.VillaRows-losses.Count<(best?.Gain??1))continue;
    List<Row> Options(int sign){
     double front=y+sign*half,back=front+sign*depth,b=Math.Min(front,back),t=Math.Max(front,back);
     var nearby=Enumerable.Range(0,lots.Length).Where(i=>lots[i].Top>b+Epsilon&&lots[i].Bottom<t-Epsilon&&lots[i].Left<r&&lots[i].Right>l).ToArray();
     var rims=streets.Where(s=>s.Shape.Top>b+Epsilon&&s.Shape.Bottom<t-Epsilon&&s.Shape.Left<r&&s.Shape.Right>l).ToArray();
     var rows=new List<Row>{new Row()};
     for(double phase=0;phase<pitch-Epsilon;phase+=2){
      var slots=new List<Slot>();double start=xmin+phase;
      start+=Math.Max(0,Math.Ceiling((l-start-Epsilon)/pitch))*pitch;
      for(double x=start;x+pitch<=r+Epsilon;x+=pitch){
       if(!Fits(x,b,x+pitch,t)||rims.Any(s=>s.Shape.Hits(x,b,x+pitch,t)))continue;
       var hits=nearby.Where(i=>lots[i].Hits(x,b,x+pitch,t)).ToArray();
       if(hits.Any(i=>fixedLots[i]))continue;
       slots.Add(new Slot{X=x,Sign=sign,Lost=hits.Where(i=>!losses.Contains(i)).ToArray()});
      }
      // A row can always extend over adjacent slots costing no further original homes.
      for(int i=0;i<slots.Count;i++){
       if(i>0&&slots[i-1].Lost.Length==0)continue;
       var lost=new HashSet<int>();
       for(int j=i;j<slots.Count;j++){
        lost.UnionWith(slots[j].Lost);
        if(j+1<slots.Count&&slots[j+1].Lost.Length==0)continue;
        int size=j-i+1;if(size<lost.Count)continue;
        var prior=rows.FirstOrDefault(row=>row.Lost.SetEquals(lost));
        if(prior!=null&&prior.Lots.Count>=size)continue;
        if(prior==null){prior=new Row{Lost=new HashSet<int>(lost)};rows.Add(prior);}
        prior.Lots=slots.GetRange(i,size);
       }
      }
     }
     rows.Add(new Row());return rows;
    }
    var sideA=Options(-1);var sideB=Options(1);
    foreach(var a in sideA)foreach(var b in sideB){
     if(o.VillaRows==1&&a.Lots.Count>0&&b.Lots.Count>0)continue;
     int lost=losses.Count+a.Lost.Count+b.Lost.Count(i=>!a.Lost.Contains(i));
     int gain=a.Lots.Count+b.Lots.Count-lost;
     if(gain<1||count+gain>o.VillaMaxBuildings)continue;
     if(best!=null&&(gain<best.Gain||gain==best.Gain&&(lost>best.LostCount||lost==best.LostCount&&len>=best.Length-1e-5)))continue;
     var allLost=new HashSet<int>(losses);allLost.UnionWith(a.Lost);allLost.UnionWith(b.Lost);
     best=new Choice{A=axis*l+normal*y,B=axis*r+normal*y,Axis=axis,Normal=normal,Gain=gain,LostCount=lost,Length=len,
      Slots=a.Lots.Concat(b.Lots).ToList(),Lost=allLost,Asset=asset,Y=y,Pitch=pitch};
    }
   }
  }
 }
}
}
