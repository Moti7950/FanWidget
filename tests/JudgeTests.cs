using System; using FanWidget;
static class T { static int bad; static void Eq(object a, object b, string n){ if(!a.Equals(b)){bad++;Console.WriteLine("FAIL "+n+": "+a+" != "+b);} }
 static Level D(string n,string p,SigState s,string pub){return Judge.Decide(n,p,new Sig(s,pub),"C:\\Windows").Level;}
 static bool Heb(string s){foreach(char c in s) if(c>=0x590&&c<=0x5FF) return true; return false;}
 static int Main(){
  Eq(D("ekrn.exe","C:\\Program Files\\ESET\\ekrn.exe",SigState.Valid,"ESET, spol. s r.o."),Level.Expected,"eset");
  Eq(D("ekrn.exe","C:\\x\\ekrn.exe",SigState.Valid,"Evil"),Level.Unsure,"eset fake pub");
  Eq(D("ekrn.exe","C:\\Users\\a\\AppData\\Local\\Temp\\ekrn.exe",SigState.None,""),Level.Suspicious,"eset temp");
  Eq(D("svchost.exe","C:\\Windows\\System32\\svchost.exe",SigState.Valid,"Microsoft Windows"),Level.Expected,"svchost");
  Eq(D("svchost.exe","C:\\Users\\a\\svchost.exe",SigState.Valid,"X"),Level.Suspicious,"fake svchost");
  Eq(D("svchost.exe","C:\\WindowsX\\svchost.exe",SigState.Valid,"X"),Level.Suspicious,"prefix trick");
  Eq(D("BrightData.exe","C:\\ProgramData\\b.exe",SigState.Valid,"Bright"),Level.Suspicious,"bright");
  Eq(D("python.exe","C:\\Py\\python.exe",SigState.Valid,"Python"),Level.Unsure,"python");
  Eq(D("foo.exe","C:\\Program Files\\foo.exe",SigState.None,""),Level.Unsure,"unsigned");
  Eq(D("foo.exe","C:\\Program Files\\foo.exe",SigState.Bad,""),Level.Suspicious,"tampered");
  Eq(D("foo.exe",null,SigState.Unreadable,""),Level.Unsure,"nopath");
  Eq(D("System",null,SigState.Unreadable,""),Level.Expected,"System"); Eq(D("Memory Compression",null,SigState.Unreadable,""),Level.Expected,"memcomp");
  Eq(D("vmmemWSL",null,SigState.Unreadable,""),Level.Expected,"wsl");
  Judge.AvFolders=new[]{Judge.AvFolder("C:\\Program Files\\NewAV\\av.exe")};
  Eq(D("zzz.exe","C:\\Program Files\\NewAV\\zzz.exe",SigState.Valid,"NewAV"),Level.Expected,"any av");
  Eq(D("zzz.exe","C:\\Program Files\\NewAV\\zzz.exe",SigState.None,""),Level.Unsure,"unsigned in av dir");
  Eq(D("zzz.exe","C:\\Program Files\\NewAVx\\zzz.exe",SigState.Valid,"q"),Level.Unsure,"av prefix");
  Eq(Judge.AvFolder("windowsdefender://")??"null","null","defender url"); Eq(Judge.AvFolder("C:\\Program Files\\x.exe")??"null","null","root"); Eq(Judge.AvFolder("C:\\Windows\\a\\x.exe")??"null","null","win");
  Eq(D("msmpeng.exe","C:\\ProgramData\\Microsoft\\Windows Defender\\MsMpEng.exe",SigState.Valid,"Microsoft Windows Publisher"),Level.Expected,"defender");
  var g=new LoadGate(); int starts=0; for(int i=0;i<100;i++) if(g.Add(7,2))starts++; Eq(starts,0,"idle");
  g.Add(100,2); g.Add(7,2); for(int i=0;i<20;i++) if(g.Add(7,2))starts++; Eq(starts,0,"spike");
  int at=-1; for(int i=0;i<30;i++) if(g.Add(40,2)){starts++; at=i*2;} Eq(starts,1,"one start"); Console.WriteLine("start after s: "+at);
  for(int i=0;i<30;i++) g.Add(5,2); Eq(g.Active,false,"ends");
  // Both languages: every program gets a text in the chosen language, and the verdict never depends on it
  string[] all={"ekrn.exe","chrome.exe","svchost.exe","System","tiworker.exe","python.exe","cmd.exe","brightdata.exe","foo.exe"}; SigState[] st={SigState.Pending,SigState.Valid,SigState.None,SigState.Bad,SigState.Unreadable};
  foreach(var n in all) foreach(var q in st) foreach(var f in new[]{null,"C:\\Windows\\"+n,"C:\\x\\"+n,"C:\\a\\Temp\\"+n}) {
    L.Use("he"); var h=Judge.Decide(n,f,new Sig(q,""),"C:\\Windows"); L.Use("en"); var e=Judge.Decide(n,f,new Sig(q,""),"C:\\Windows");
    Eq(h.Level,e.Level,"same verdict "+n+q); Eq(Heb(h.Reason),true,"hebrew "+n+q); Eq(Heb(e.Reason+e.Label),false,"english "+n+q); }
  foreach(Level l in Enum.GetValues(typeof(Level))) { L.Use("he"); Eq(Heb(View.Word(l)),true,"word he"); L.Use("en"); Eq(Heb(View.Word(l)),false,"word en"); }
  Console.WriteLine(bad==0?"ALL OK":"BAD "+bad); return bad; } }
