using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

public sealed class Server {
    public string Id = Guid.NewGuid().ToString("N");
    public string Name = "", Host = "", User = "", Port = "", Key = "", KnownHosts = "";
    public override string ToString() { return String.IsNullOrWhiteSpace(Name) ? L.T("New server") : Name; }
    static bool PortNumber(string input,out int value){
        return Int32.TryParse(input,NumberStyles.None,CultureInfo.InvariantCulture,out value)&&value>=1&&value<=65535;
    }
    static bool IPv6(string host){
        string[] scope=host.Split('%');System.Net.IPAddress address;
        return scope.Length<=2&&(scope.Length==1||Regex.IsMatch(scope[1],@"\A[A-Za-z0-9_.-]+\z"))&&
            System.Net.IPAddress.TryParse(scope[0],out address)&&address.AddressFamily==System.Net.Sockets.AddressFamily.InterNetworkV6;
    }
    public bool Endpoint(out string hostname,out string port){
        hostname=(Host??"").Trim();port=(Port??"").Trim();
        string embedded=null;int declared=0;
        if(port!=""&&!PortNumber(port,out declared))return false;
        if(hostname.StartsWith("[")){
            var match=Regex.Match(hostname,@"\A\[([^\]]+)\](?::([0-9]+))?\z");
            if(!match.Success||!IPv6(match.Groups[1].Value))return false;
            hostname=match.Groups[1].Value;if(match.Groups[2].Success)embedded=match.Groups[2].Value;
        }else if(hostname.Count(c=>c==':')>1){
            if(!IPv6(hostname))return false;
        }else{
            string[] parts=hostname.Split(':');hostname=parts[0];
            if(parts.Length==2)embedded=parts[1];
            if(!Regex.IsMatch(hostname,@"\A[a-zA-Z0-9_][a-zA-Z0-9._-]*\z"))return false;
            if(Regex.IsMatch(hostname,@"\A[0-9]+(?:\.[0-9]+){3}\z")){
                byte octet;
                if(hostname.Split('.').Any(part=>!Byte.TryParse(part,NumberStyles.None,CultureInfo.InvariantCulture,out octet)))return false;
            }
        }
        if(embedded!=null){
            int inline;
            if(!PortNumber(embedded,out inline)||(declared!=0&&declared!=inline))return false;
            port=inline.ToString(CultureInfo.InvariantCulture);
        }
        return true;
    }
    public bool Valid() {
        string host,port;
        return Name.Length>0 && Endpoint(out host,out port) &&
            (User=="" || Regex.IsMatch(User,@"\A[a-zA-Z0-9_][a-zA-Z0-9_.-]*\z")) &&
            (Key=="" || (Path.IsPathRooted(Key) && File.Exists(Key))) &&
            (KnownHosts=="" || (Path.IsPathRooted(KnownHosts) && File.Exists(KnownHosts)));
    }
}
public sealed class Preferences {
    public string Language = L.FromCulture(CultureInfo.CurrentUICulture);
    public List<Server> Servers = new List<Server>();
    public int GpuSeconds=30, DiskSeconds=300, MaxTransparency=50;
    public double Transparency=14;
    public bool Startup;
    public static readonly string DirectoryPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SpectrumResourceMonitor");
    static string SettingsFile { get { return Path.Combine(DirectoryPath,"settings.json"); } }
    public static Preferences Load() {
        if(!File.Exists(SettingsFile))return new Preferences();
        var settings=new JavaScriptSerializer().Deserialize<Preferences>(File.ReadAllText(SettingsFile));
        if(settings==null || settings.Servers==null)throw new InvalidDataException(SettingsFile);
        return settings;
    }
    public static void Write(string name,string contents) {
        Directory.CreateDirectory(DirectoryPath);
        string target=Path.Combine(DirectoryPath,name), temp=target+"."+Guid.NewGuid().ToString("N")+".tmp";
        try {
            File.WriteAllText(temp,contents,new UTF8Encoding(false));
            if(File.Exists(target))File.Replace(temp,target,null);else File.Move(temp,target);
        } finally { if(File.Exists(temp))File.Delete(temp); }
    }
    public void Save() { Write("settings.json",new JavaScriptSerializer().Serialize(this)); }
    public Preferences Clone() {
        var json=new JavaScriptSerializer();return json.Deserialize<Preferences>(json.Serialize(this));
    }
}
public static class L {
    // Display order follows the English country names for the selected locales.
    public static readonly string[] Codes={"zh","zh-HK","zh-TW","fr","de","ja","ko","es","en"};
    public static readonly string[] Names={"简体中文（中国大陆）","繁體中文（中國港澳）","繁體中文（中國台灣）","Français","Deutsch","日本語","한국어","Español","English"};
    static readonly Dictionary<string,string[]> words=new Dictionary<string,string[]>();
    static int index;
    static L() {
        foreach(string line in File.ReadAllLines(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"languages.tsv"),Encoding.UTF8)) {
            if(line.Length==0)continue;
            var cells=line.Split('\t');if(cells.Length!=Codes.Length+1)throw new InvalidDataException("languages.tsv: "+cells[0]);
            words.Add(cells[0],cells.Skip(1).ToArray());
        }
        Set(L.FromCulture(CultureInfo.CurrentUICulture));
    }
    public static string FromCulture(CultureInfo culture) {
        if(culture.TwoLetterISOLanguageName!="zh")return culture.TwoLetterISOLanguageName;
        var parts=culture.Name.ToUpperInvariant().Split('-');
        if(parts.Contains("HK") || parts.Contains("MO"))return "zh-HK";
        if(parts.Contains("TW") || parts.Contains("HANT") || parts.Contains("CHT"))return "zh-TW";
        return "zh";
    }
    public static void Set(string code) { index=Array.IndexOf(Codes,code);if(index<0)index=Codes.Length-1; }
    public static string T(string key) { return words[key][index]; }
    public static string F(string key,params object[] args) { return String.Format(T(key),args); }
}

