using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http.Features;
var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseUrls("http://127.0.0.1:5080");
builder.Services.Configure<FormOptions>(o => o.MultipartBodyLengthLimit = 12 * 1024 * 1024);
var app = builder.Build();
app.UseDefaultFiles(); app.UseStaticFiles();
var gate = new SemaphoreSlim(1);
var modelDir = Path.Combine(app.Environment.ContentRootPath,"engine","orus_v0");
var pythonPath = Environment.GetEnvironmentVariable("OCR_PYTHON") ?? Path.Combine(app.Environment.ContentRootPath,".venv",OperatingSystem.IsWindows()?"Scripts/python.exe":"bin/python");
var modelReady = () => File.Exists(pythonPath) && File.Exists(Path.Combine(modelDir,"run.py")) && File.Exists(Path.Combine(modelDir,"det.onnx")) && File.Exists(Path.Combine(modelDir,"orus_rec.onnx"));
app.Logger.LogInformation("Local AI model files present: {Ready}",modelReady());
app.MapGet("/api/health", () => Results.Ok(new {version="2.1", aiFilesPresent=modelReady()}));
app.MapPost("/api/ocr", async (HttpRequest request, CancellationToken ct) => {
 if (!request.HasFormContentType) return Results.BadRequest(new {error="Upload an image."});
 var form = await request.ReadFormAsync(ct); var file = form.Files.GetFile("image");
 if(file is null || file.Length == 0 || file.Length > 10*1024*1024) return Results.BadRequest(new {error="Choose an image under 10 MB."});
 var lang = form["language"].ToString(); if(lang is not ("ben+eng" or "ben" or "eng")) lang="ben+eng";
 var mode = form["mode"].ToString(); if(mode is not ("3" or "6" or "11")) mode="3";
 await gate.WaitAsync(ct); var dir=Path.Combine(Path.GetTempPath(),"banglaocr-"+Guid.NewGuid().ToString("N"));
 try {
 Directory.CreateDirectory(dir); var ext=Path.GetExtension(file.FileName).ToLowerInvariant();
 if(ext is not (".jpg" or ".jpeg" or ".png" or ".webp" or ".bmp" or ".tif" or ".tiff")) return Results.BadRequest(new {error="Unsupported image extension."});
 var input=Path.Combine(dir,"input"+ext);
 await using(var stream=File.Create(input)) await file.CopyToAsync(stream,ct);
 var output=Path.Combine(dir,"result");
 var handwritten=form["engine"].ToString() != "printed";
 string text; var scores=new List<double>(); System.Text.Json.JsonElement? metadata=null;
 if(handwritten){
 if(!modelReady()) return Results.Problem("Local V0 model or Python environment missing. See README.",statusCode:503);
 var script=Path.Combine(modelDir,"run.py");
 var ai=new ProcessStartInfo(pythonPath){WorkingDirectory=modelDir,UseShellExecute=false,RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8,CreateNoWindow=true};
 ai.Environment["HF_HUB_OFFLINE"]="1";
 ai.Environment["TRANSFORMERS_OFFLINE"]="1";
 ai.Environment["PYTHONIOENCODING"]="utf-8";
 foreach(var arg in new[]{script,input,"--json"}) ai.ArgumentList.Add(arg);
 using var proc=Process.Start(ai) ?? throw new InvalidOperationException();
 var stdout=proc.StandardOutput.ReadToEndAsync(); var err=proc.StandardError.ReadToEndAsync();
 using var limit=CancellationTokenSource.CreateLinkedTokenSource(ct); limit.CancelAfter(TimeSpan.FromMinutes(10));
 try{await proc.WaitForExitAsync(limit.Token);}catch(OperationCanceledException){if(!proc.HasExited)proc.Kill(true);await proc.WaitForExitAsync();return Results.Problem("AI recognition timed out.",statusCode:504);}
 if(proc.ExitCode!=0){app.Logger.LogWarning("AI engine exited with code {Code}",proc.ExitCode); if(app.Environment.IsDevelopment() && Environment.GetEnvironmentVariable("OCR_DEBUG") == "1") app.Logger.LogWarning("AI stderr: {Error}",await err);return Results.Problem("AI engine failed. Run the setup and CLI smoke test in README.");}
 using var doc=System.Text.Json.JsonDocument.Parse(await stdout);
 var root=doc.RootElement;
 if(root.ValueKind==System.Text.Json.JsonValueKind.Array && root.GetArrayLength()>0)root=root[0];
 if(root.ValueKind!=System.Text.Json.JsonValueKind.Object || !root.TryGetProperty("text",out var value) || value.ValueKind!=System.Text.Json.JsonValueKind.String)return Results.Problem("Unexpected AI output format; check upstream CLI version.");
 text=(value.GetString()??"").Trim().Normalize(NormalizationForm.FormC);
 metadata=root.Clone();
 if(root.TryGetProperty("lines",out var lines) && lines.ValueKind==System.Text.Json.JsonValueKind.Array)
 foreach(var line in lines.EnumerateArray()) if(line.TryGetProperty("conf",out var c) && c.TryGetDouble(out var score) && score>=0 && score<=1) scores.Add(score*100);
 }else{

 var psi=new ProcessStartInfo(Environment.GetEnvironmentVariable("TESSERACT_PATH") ?? "tesseract") {UseShellExecute=false,RedirectStandardError=true,CreateNoWindow=true};
 foreach(var arg in new[]{input,output,"-l",lang,"--oem","1","--psm",mode,"txt","tsv"}) psi.ArgumentList.Add(arg);
 using var process=Process.Start(psi) ?? throw new InvalidOperationException("Cannot start OCR.");
 var stderr=process.StandardError.ReadToEndAsync(); using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct); timeout.CancelAfter(TimeSpan.FromSeconds(90));
 try { await process.WaitForExitAsync(timeout.Token); } catch(OperationCanceledException) { if(!process.HasExited) process.Kill(true); await process.WaitForExitAsync(); return Results.Problem("OCR timed out or was cancelled.",statusCode:504); }
 if(process.ExitCode!=0) return Results.BadRequest(new {error="OCR failed. Check image format and installed language models."});
 text=(await File.ReadAllTextAsync(output+".txt",ct)).Trim().Normalize(NormalizationForm.FormC);
 foreach(var line in File.ReadLines(output+".tsv").Skip(1)){var cols=line.Split('\t'); if(cols.Length>=12 && cols[0]=="5" && !string.IsNullOrWhiteSpace(cols[11]) && double.TryParse(cols[10],NumberStyles.Float,CultureInfo.InvariantCulture,out var score) && score>=0) scores.Add(score);}
 }
 var fields=new Dictionary<string,string>();
 var labels=new Dictionary<string,string>{{"name","Name|নাম"},{"fatherName","Father(?:'s)? Name|পিতার নাম|বাবার নাম"},{"motherName","Mother(?:'s)? Name|মাতার নাম|মায়ের নাম"},{"address","Address|ঠিকানা"},{"dateOfBirth","Date of Birth|DOB|জন্ম তারিখ|জন্মতারিখ"},{"mobile","Mobile(?: No\\.?)?|Phone|মোবাইল(?: নম্বর)?|ফোন"},{"email","Email|ইমেইল"},{"idNumber","ID(?: Number| No\\.?)?|NID|জাতীয় পরিচয়পত্র নম্বর"}};
 foreach(var (key,pattern) in labels){var match=Regex.Match(text,@"^\s*(?:"+pattern+@")\s*[:：\-]\s*([^\r\n]+)",RegexOptions.IgnoreCase|RegexOptions.Multiline); if(match.Success) fields[key]=match.Groups[1].Value.Trim();}
 return Results.Ok(new {text,fields,confidence=scores.Count==0?(double?)null:Math.Round(scores.Average(),2),metadata});
 } catch(System.ComponentModel.Win32Exception){return Results.Problem("OCR executable not found. Check setup instructions.");} catch(Exception ex){app.Logger.LogWarning("OCR processing failed: {Type}",ex.GetType().Name);return Results.Problem("Unable to process this image.");} finally {try{Directory.Delete(dir,true);}catch{} gate.Release();}
});
app.Run();
