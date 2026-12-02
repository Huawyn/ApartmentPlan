using System;
using System.IO;
using System.Reflection;
using System.Text.Json;
var assembly=Assembly.Load(File.ReadAllBytes(args[0]));
if(!string.IsNullOrEmpty(assembly.Location))throw new Exception("Expected byte-loaded assembly with empty Location");
var languageDir=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(args[0]))!, "lang");
foreach(var file in Directory.GetFiles(languageDir, "*.json")){
 var language=Path.GetFileNameWithoutExtension(file);
 using var stream=assembly.GetManifestResourceStream("ApartmentPlan.lang."+language+".json")??throw new Exception("Missing resource "+language);
 using var bytes=new MemoryStream();
 stream.CopyTo(bytes);
 if(!bytes.ToArray().AsSpan().SequenceEqual(File.ReadAllBytes(file)))throw new Exception("Embedded and loose files differ: "+language);
 using var json=JsonDocument.Parse(bytes.ToArray());
 foreach(var key in new[]{"AP.Layout","AP.Display","AP.Input","AP.Draw","AP.save","AP.Option.Language","AP.GameLanguage","AP.TextDirection"})if(!json.RootElement.TryGetProperty(key,out var v)||string.IsNullOrWhiteSpace(v.GetString()))throw new Exception("Missing key "+key);
 Console.WriteLine("PASS byte-loaded DLL Location empty; embedded "+language+" readable");
}
