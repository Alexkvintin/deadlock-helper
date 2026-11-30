using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace DeadlockOverlay {
 // Only the replay header is used. No game client or local game files are accessed.
 public static class ReplayDemoHeader {
  const int CompressedLimit=1024*1024;
  const int HeaderLimit=64*1024;
  static readonly Regex host=new Regex(@"\Areplay[0-9]{1,6}\.valve\.net\z",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
  static readonly Regex version=new Regex(@"/citadel_v([0-9]{4,5})/citadel$",RegexOptions.CultureInvariant);
  static readonly byte[] magic=Encoding.ASCII.GetBytes("PBDEMS2\0");
  public static bool DecoderAvailable{get{return File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"libzstd.dll"));}}
  public static int Fetch(long match,CancellationToken token){
   if(match<=0||!DecoderAvailable)return 0;
   Uri uri=Resolve(match,token);
   if(uri==null)return 0;
   token.ThrowIfCancellationRequested();
   var request=(HttpWebRequest)WebRequest.Create(uri);
   request.AllowAutoRedirect=false;request.Timeout=7000;request.ReadWriteTimeout=7000;request.UserAgent="DeadlockHelper/1.9";
   request.AddRange(0,CompressedLimit-1);
   using(token.Register(()=>request.Abort()))try{
    using(var response=(HttpWebResponse)request.GetResponse()){
     if(response.StatusCode!=HttpStatusCode.PartialContent||response.ContentLength<=0||response.ContentLength>CompressedLimit)return 0;
     using(var stream=response.GetResponseStream())using(var bytes=new MemoryStream()){
      byte[] buffer=new byte[8192];int count;
      while((count=stream.Read(buffer,0,buffer.Length))>0){
       token.ThrowIfCancellationRequested();if(bytes.Length+count>CompressedLimit)return 0;
       bytes.Write(buffer,0,count);
      }
      return Identify(bytes.ToArray());
     }
    }
   }catch(WebException){token.ThrowIfCancellationRequested();return 0;}
  }
  internal static Uri Resolve(long match,CancellationToken token){
   var info=Json.Obj(ArchiveTransport.Get("/v1/matches/"+match+"/salts",token));
   Uri uri;
   if(Json.Number(info,"match_id")!=match||
    !Uri.TryCreate(Json.Str(info,"demo_url"),UriKind.Absolute,out uri)||
    uri.Scheme!="https"&&uri.Scheme!="http"||!host.IsMatch(uri.Host)||!uri.IsDefaultPort||uri.UserInfo.Length>0||
    uri.Query.Length>0||uri.Fragment.Length>0||!Regex.IsMatch(uri.AbsolutePath,@"\A/1422450/"+match.ToString(CultureInfo.InvariantCulture)+@"_[0-9]+\.dem(?:\.(?:bz2|zst))?\z"))return null;
   return uri;
  }
  public static int Identify(byte[] region){
   if(region==null||region.Length<32||region.Length>CompressedLimit)return 0;
   if(region[0]==0x28&&region[1]==0xb5&&region[2]==0x2f&&region[3]==0xfd){
    if(!DecoderAvailable)return 0;
    try{region=DecodePrefix(region);}
    catch(DllNotFoundException){return 0;}catch(EntryPointNotFoundException){return 0;}catch(BadImageFormatException){return 0;}
   }
   if(region.Length<21||!magic.SequenceEqualPrefix(region))return 0;
   int offset=16;
   uint command,tick,size;
   if(!ReadVarint(region,ref offset,out command)||command!=1||!ReadVarint(region,ref offset,out tick)||
    !ReadVarint(region,ref offset,out size)||size==0||size>4096||size>region.Length-offset)return 0;
   int end=offset+(int)size;
   while(offset<end){
    uint field,value;
    if(!ReadVarint(region,ref offset,out field)||offset>end)return 0;
    switch(field&7){
     case 0:if(!ReadVarint(region,ref offset,out value))return 0;break;
     case 1:offset+=8;break;
     case 5:offset+=4;break;
     case 2:
      if(!ReadVarint(region,ref offset,out value)||value>end-offset)return 0;
      if(field>>3==6){
       var match=version.Match(Encoding.UTF8.GetString(region,offset,(int)value));
       int build;
       return match.Success&&int.TryParse(match.Groups[1].Value,out build)&&build>=5000&&build<=20000?build:0;
      }
      offset+=(int)value;break;
     default:return 0;
    }
   }
   return 0;
  }
  static bool SequenceEqualPrefix(this byte[] prefix,byte[] value){
   for(int i=0;i<prefix.Length;i++)if(prefix[i]!=value[i])return false;
   return true;
  }
  static bool ReadVarint(byte[] raw,ref int offset,out uint value){
   value=0;
   for(int shift=0;shift<32&&offset<raw.Length;shift+=7){
    byte data=raw[offset++];if(shift==28&&(data&0xf0)!=0)return false;
    value|=(uint)(data&127)<<shift;if((data&128)==0)return true;
   }
   return false;
  }
  [StructLayout(LayoutKind.Sequential)]
  struct Buffer {public IntPtr Pointer;public UIntPtr Size,Position;}
  [DllImport("libzstd",CallingConvention=CallingConvention.Cdecl),DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32)]
  static extern IntPtr ZSTD_createDCtx();
  [DllImport("libzstd",CallingConvention=CallingConvention.Cdecl),DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32)]
  static extern UIntPtr ZSTD_freeDCtx(IntPtr context);
  [DllImport("libzstd",CallingConvention=CallingConvention.Cdecl),DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32)]
  static extern UIntPtr ZSTD_DCtx_setParameter(IntPtr context,int parameter,int value);
  [DllImport("libzstd",CallingConvention=CallingConvention.Cdecl),DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32)]
  static extern UIntPtr ZSTD_decompressStream(IntPtr context,ref Buffer output,ref Buffer input);
  [DllImport("libzstd",CallingConvention=CallingConvention.Cdecl),DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32)]
  static extern uint ZSTD_isError(UIntPtr value);
  static byte[] DecodePrefix(byte[] input){
   var context=ZSTD_createDCtx();
   if(context==IntPtr.Zero)return new byte[0];
   var output=new byte[HeaderLimit];
   GCHandle source=default(GCHandle),destination=default(GCHandle);
   try{
    const int maximumWindowLog=100;
    if(ZSTD_isError(ZSTD_DCtx_setParameter(context,maximumWindowLog,23))!=0)return new byte[0];
    source=GCHandle.Alloc(input,GCHandleType.Pinned);destination=GCHandle.Alloc(output,GCHandleType.Pinned);
    var read=new Buffer{Pointer=source.AddrOfPinnedObject(),Size=(UIntPtr)input.Length};
    var write=new Buffer{Pointer=destination.AddrOfPinnedObject(),Size=(UIntPtr)output.Length};
    while(read.Position.ToUInt64()<read.Size.ToUInt64()&&write.Position.ToUInt64()<40*1024){
     var prior=read.Position;
     if(ZSTD_isError(ZSTD_decompressStream(context,ref write,ref read))!=0)return new byte[0];
     if(prior==read.Position)break;
    }
    Array.Resize(ref output,(int)write.Position.ToUInt64());return output;
   }finally{
    if(source.IsAllocated)source.Free();
    if(destination.IsAllocated)destination.Free();
    ZSTD_freeDCtx(context);
   }
  }
 }
}
