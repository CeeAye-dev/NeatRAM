// SPDX-License-Identifier: MIT
// Copyright (c) 2026 Clarence Apat
using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using System.Collections.Generic;

internal sealed class NeatForm : Form {
 [StructLayout(LayoutKind.Sequential)] internal struct Mem {
  public uint length,load; public ulong total,available,pf,apf,virt,avirt,extra;
 }
 [StructLayout(LayoutKind.Sequential)] struct Counters {
  public uint cb,faults; public UIntPtr peak,working,p1,p2,n1,n2,pf,peakpf;
 }
 [DllImport("kernel32.dll",SetLastError=true)] static extern bool GlobalMemoryStatusEx(ref Mem m);
 [DllImport("kernel32.dll",SetLastError=true)] static extern IntPtr OpenProcess(uint access,bool inherit,int pid);
 [DllImport("kernel32.dll",SetLastError=true)] static extern bool CloseHandle(IntPtr h);
 [DllImport("kernel32.dll",SetLastError=true)] static extern bool GetProcessTimes(IntPtr h,out long created,out long exit,out long kernel,out long user);
 [DllImport("kernel32.dll",SetLastError=true)] static extern bool GetExitCodeProcess(IntPtr h,out uint code);
 [DllImport("psapi.dll",SetLastError=true)] static extern bool EmptyWorkingSet(IntPtr h);
 [DllImport("psapi.dll",SetLastError=true)] static extern bool GetProcessMemoryInfo(IntPtr h,ref Counters c,uint size);
 const uint Query=0x400, SetQuota=0x100;
 sealed class Choice {
  public readonly int Id; public readonly long Born; public readonly string Name;
  public Choice(int id,long born,string name){Id=id;Born=born;Name=name;}
  public override string ToString(){return Id==0?Name:Name+" (PID "+Id+")";}
 }
 static bool GetMem(out Mem m){m=new Mem();m.length=(uint)Marshal.SizeOf(typeof(Mem));return GlobalMemoryStatusEx(ref m)&&m.total>0;}
 static ulong Working(IntPtr h){
  Counters c=new Counters();c.cb=(uint)Marshal.SizeOf(typeof(Counters));
  if(!GetProcessMemoryInfo(h,ref c,c.cb)) throw new System.ComponentModel.Win32Exception();
  return c.working.ToUInt64();
 }
 static bool CheckIdentity(IntPtr h,Choice c){
  long born,e,k,u; uint status;
  return GetProcessTimes(h,out born,out e,out k,out u)&&born==c.Born&&e==0&&GetExitCodeProcess(h,out status)&&status==259;
 }
 static Tuple<ulong,ulong> CleanOne(Choice app){
  if(app.Id<=4||app.Id==Process.GetCurrentProcess().Id)throw new InvalidOperationException("Choose a different app.");
  var h=OpenProcess(Query|SetQuota,false,app.Id);
  if(h==IntPtr.Zero)throw new InvalidOperationException("Windows did not allow access to this app.");
  try {
   if(!CheckIdentity(h,app)) throw new InvalidOperationException("This app changed or closed. Reopen the list.");
   var before=Working(h);
   if(!EmptyWorkingSet(h)) throw new System.ComponentModel.Win32Exception();
   return Tuple.Create(before,Working(h));
  } finally { CloseHandle(h); }
 }
 static long Delta(ulong first,ulong last){return (long)first-(long)last;}
 static string MiB(ulong b){return (b/1048576.0).ToString("0.0")+" MiB";}
 static string GiB(ulong b){return (b/1073741824.0).ToString("0.0")+" GB";}
 [DllImport("user32.dll")] static extern bool ReleaseCapture();
 [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h,int msg,IntPtr w,IntPtr l);
 readonly Label title,amount,metric,hint,result,pick,brand,versionFooter;
 readonly Panel header; Panel settingsPanel;
 readonly Button mini,exitButton; Button backButton;
 Icon appIcon, trayNumber;
 NotifyIcon tray;
 ContextMenuStrip trayMenu;
 int trayValue=-2;
 [DllImport("user32.dll",SetLastError=true)] static extern bool DestroyIcon(IntPtr handle);
 readonly Panel card,track,fill;
 readonly ComboBox apps;
 readonly Button clean,theme,settings;
 readonly System.Windows.Forms.Timer monitor;
 bool exitRequested, dark, busy, confirming, autoArmed, showDetails=true, confirmManual=true, resettingManualConsent; Func<DialogResult> testConsent=null; int threshold=80; readonly AutoGate autoGate=new AutoGate();
 CheckBox autoSwitch, resultSwitch, startupSwitch, confirmManualSwitch; Button aboutButton; Panel aboutPanel; Label aboutAuthor,aboutVersion; Button aboutBack,licenseButton; const string AppLicense="MIT License\r\n\r\nCopyright (c) 2026 Clarence Apat\r\n\r\nPermission is hereby granted, free of charge, to any person obtaining a copy\r\nof this software and associated documentation files (the \"Software\"), to deal\r\nin the Software without restriction, including without limitation the rights\r\nto use, copy, modify, merge, publish, distribute, sublicense, and/or sell\r\ncopies of the Software, and to permit persons to whom the Software is\r\nfurnished to do so, subject to the following conditions:\r\n\r\nThe above copyright notice and this permission notice shall be included in all\r\ncopies or substantial portions of the Software.\r\n\r\nTHE SOFTWARE IS PROVIDED \"AS IS\", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR\r\nIMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,\r\nFITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE\r\nAUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER\r\nLIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,\r\nOUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE\r\nSOFTWARE.\r\n"; bool mockedStartup, resettingStartup; int mainHeight; NumericUpDown thresholdInput; Label autoTarget;
 readonly bool testMode;
 string PreferencePath(){return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"NeatRAM-Preview","preferences-v1.txt");}
 void LoadPreferences(){
  if(testMode)return;
  try{foreach(var line in File.ReadAllLines(PreferencePath())){
   if(line=="dark=1")dark=true;if(line=="showDetails=0")showDetails=false;if(line=="confirmManual=0")confirmManual=false;int value;if(line.StartsWith("threshold=",StringComparison.Ordinal)&&int.TryParse(line.Substring(10),out value)&&value>=60&&value<=90)threshold=value;
  }}catch(IOException){}catch(UnauthorizedAccessException){}
 }
 void SavePreferences(){
  if(testMode)return;
  try{
   var file=PreferencePath();Directory.CreateDirectory(Path.GetDirectoryName(file));
   File.WriteAllLines(file,new[]{"dark="+(dark?"1":"0"),"threshold="+threshold,"showDetails="+(showDetails?"1":"0"),"confirmManual="+(confirmManual?"1":"0")});
  }catch(IOException){}catch(UnauthorizedAccessException){}
 }
 IntPtr checkHandle=IntPtr.Zero;
 ulong beforeFollow;
 DateTime followAt;
 const int AppPidLimit=4;
 static readonly HashSet<string> Excluded=new HashSet<string>(StringComparer.OrdinalIgnoreCase){"idle","system","registry","smss","csrss","wininit","services","lsass","svchost","winlogon","dwm","memreduct"};

 public NeatForm(bool test){
  testMode=test;LoadPreferences();
  Text="NeatRAM"; StartPosition=FormStartPosition.CenterScreen; ClientSize=new Size(280,361);
  FormBorderStyle=FormBorderStyle.None; MaximizeBox=false; MinimizeBox=true; ShowInTaskbar=true;
  Font=new Font("Segoe UI",9F); AutoScaleDimensions=new SizeF(96F,96F); AutoScaleMode=AutoScaleMode.Dpi;
  appIcon=Icon.ExtractAssociatedIcon(Application.ExecutablePath); Icon=appIcon;
  header=new Panel(){Location=new Point(0,0),Size=new Size(280,42)};
  header.MouseDown+=DragHeader; header.Paint+=delegate(object o,PaintEventArgs e){
   using(var p=new Pen(dark?Color.FromArgb(56,56,66):Color.FromArgb(222,222,227)))e.Graphics.DrawLine(p,0,header.Height-1,header.Width,header.Height-1);
   if(appIcon!=null){int n=(int)(header.Height*.56);e.Graphics.DrawIcon(appIcon,new Rectangle((int)(header.Height*.27),(header.Height-n)/2,n,n));}
  };
  Controls.Add(header);
  brand=LabelAt(header,"NeatRAM",40,11,86,23,11,true);brand.MouseDown+=DragHeader;
  card=new Panel(){Location=new Point(13,53),Size=new Size(254,107)};
  Controls.Add(card);
  title=LabelAt(card,"Physical Memory",12,9,230,20,10,true);
  amount=LabelAt(card,"...",12,27,230,40,25,true);
  track=new Panel(){Location=new Point(12,72),Size=new Size(230,6)};
  fill=new Panel(){Location=new Point(0,0),Size=new Size(0,6)};track.Controls.Add(fill);card.Controls.Add(track);
  metric=LabelAt(card,"Reading physical RAM...",12,85,231,19,8.5F,false);
  pick=LabelAt(this,"Choose an app",13,172,253,18,9,true);
  hint=LabelAt(this,"Only the selected app's RAM is affected.",13,194,254,30,8.5F,false);
  apps=new ComboBox(){DropDownStyle=ComboBoxStyle.DropDownList,Location=new Point(13,226),Width=254,AccessibleName="Choose an app"};
  Controls.Add(apps);

  clean=ButtonAt("Clean RAM",13,261,254,35);clean.Font=new Font(Font,FontStyle.Bold);
  clean.Click+=delegate{RequestClean();};clean.Enabled=false;
  result=LabelAt(this,"Select an app to begin.",13,305,254,34,8.25F,false);
  versionFooter=LabelAt(this,"v1.4",13,342,254,15,7.5F,false);versionFooter.TextAlign=ContentAlignment.MiddleCenter;
  theme=CaptionButton("Switch light or dark theme",150,0);
  settings=CaptionButton("Settings",180,1);
  mini=CaptionButton("Minimize",210,2);mini.Click+=delegate{WindowState=FormWindowState.Minimized;};
  exitButton=CaptionButton("Close",240,3);exitButton.Click+=delegate{Close();};
   theme.Click+=delegate{dark=!dark;PaintTheme();SavePreferences();};
   settings.Click+=delegate{if(aboutPanel!=null&&aboutPanel.Visible)ShowAbout(false);else ShowSettings();};
  apps.DropDown+=delegate{if(!busy)LoadApps();};
  apps.SelectedIndexChanged+=delegate{
   var selected=apps.SelectedItem as Choice;
   hint.Text=selected!=null&&selected.Id==0?"Clean applies to eligible open apps, not Windows services.":"Only the selected app's RAM is affected.";
   EnableClean();
  };
  InitializeTray();Shown+=delegate{ReadRAM();tray.Visible=true;};
  monitor=new System.Windows.Forms.Timer(){Interval=2000}; monitor.Tick+=delegate{bool foreground=Visible&&WindowState!=FormWindowState.Minimized; ReadRAM(foreground,true); if(checkHandle!=IntPtr.Zero)Follow();}; monitor.Start(); Resize+=delegate{if(WindowState==FormWindowState.Minimized){monitor.Interval=6000;}else{monitor.Interval=2000;ReadRAM();}};
  FormClosing+=delegate(object o,FormClosingEventArgs e){
    if(e.CloseReason!=CloseReason.UserClosing)return;
    if(!exitRequested && ReadStartup()){
     e.Cancel=true;Hide();return;
    }
    if(busy)e.Cancel=true;
   };
   VisibleChanged+=delegate{
    if(!Visible||WindowState==FormWindowState.Minimized)monitor.Interval=6000;
    else{monitor.Interval=2000;ReadRAM();}
   };
  FormClosed+=delegate{monitor.Dispose();ReleaseFollow();if(tray!=null){tray.Visible=false;tray.Dispose();}if(trayMenu!=null)trayMenu.Dispose();if(trayNumber!=null)trayNumber.Dispose();if(appIcon!=null)appIcon.Dispose();};
  PaintTheme();
 }
 CheckBox AddToggle(string name,string detail,int y,bool initial){
  LabelAt(settingsPanel,name,13,y,178,20,9,true);
  LabelAt(settingsPanel,detail,13,y+20,185,20,8.25F,false);
  var b=new CheckBox(){Appearance=Appearance.Button,AutoCheck=true,Checked=initial,TextAlign=ContentAlignment.MiddleCenter,
   Location=new Point(214,y+1),Size=new Size(53,26),FlatStyle=FlatStyle.Flat,AccessibleName=name,UseVisualStyleBackColor=false};
  b.Font=new Font("Segoe UI",8.25F,FontStyle.Bold);
  settingsPanel.Controls.Add(b);return b;
 }
 void PaintSwitch(CheckBox b){
  b.Text=b.Checked?"On":"Off";
  b.BackColor=b.Checked?Color.FromArgb(186,25,57):dark?Color.FromArgb(45,45,54):Color.FromArgb(239,239,243);
  b.ForeColor=b.Checked?Color.White:Ink();
  b.FlatAppearance.BorderColor=dark?Color.FromArgb(92,92,106):Color.FromArgb(199,199,207);
  b.FlatAppearance.CheckedBackColor=Color.FromArgb(186,25,57);
 }
 void DragHeader(object sender,MouseEventArgs e){if(e.Button==MouseButtons.Left){ReleaseCapture();SendMessage(Handle,0xA1,new IntPtr(2),IntPtr.Zero);}}
 Button CaptionButton(string name,int x,int kind){
  var b=ButtonAt("",x,5,28,31);header.Controls.Add(b);b.AccessibleName=name;
  b.Paint+=delegate(object o,PaintEventArgs e){DrawIcon(e.Graphics,b.ClientRectangle,kind);};return b;
 }
 Label LabelAt(Control root,string text,int x,int y,int w,int h,float size,bool bold){
  Label l=new Label(){Text=text,Location=new Point(x,y),Size=new Size(w,h),Font=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular)};
  root.Controls.Add(l);return l;
 }
 Button ButtonAt(string text,int x,int y,int w,int h){
  var b=new Button(){Text=text,Location=new Point(x,y),Size=new Size(w,h),FlatStyle=FlatStyle.Flat,UseVisualStyleBackColor=false};
  Controls.Add(b);return b;
 }
 Color Ink(){return dark?Color.FromArgb(246,245,247):Color.FromArgb(33,33,39);}
 void PaintTheme(){
  var baseColor=dark?Color.FromArgb(26,26,31):Color.FromArgb(250,250,251);
  var surface=dark?Color.FromArgb(36,36,43):Color.FromArgb(240,240,242);
  var line=dark?Color.FromArgb(64,64,72):Color.FromArgb(222,222,227);
  var muted=dark?Color.FromArgb(182,181,193):Color.FromArgb(91,91,102);
  BackColor=baseColor;ForeColor=Ink();header.BackColor=baseColor;header.Invalidate();brand.ForeColor=Ink();card.BackColor=surface;track.BackColor=line;
  if(settingsPanel!=null){settingsPanel.BackColor=baseColor;
  foreach(Control control in settingsPanel.Controls)control.ForeColor=control.Tag as string=="accent"?(dark?Color.FromArgb(251,84,117):Color.FromArgb(167,23,51)):Ink();}
   if(aboutPanel!=null){
    aboutPanel.BackColor=baseColor;
    foreach(Control entry in aboutPanel.Controls){
     entry.ForeColor=Ink();
     var button=entry as Button;
     if(button!=null){button.BackColor=surface;button.FlatAppearance.BorderColor=line;}
    }
   }
   if(thresholdInput!=null){
    Color numberInk=dark?Color.White:Color.Black;
    thresholdInput.BackColor=surface;thresholdInput.ForeColor=numberInk;
    foreach(Control entry in thresholdInput.Controls){
     if(entry is TextBox){entry.BackColor=surface;entry.ForeColor=numberInk;}
    }
    thresholdInput.Invalidate(true);
   }
  fill.BackColor=dark?Color.FromArgb(251,84,117):Color.FromArgb(199,29,59);
  foreach(var l in new[]{title,amount,pick})l.ForeColor=Ink();
  foreach(var l in new[]{metric,hint,result,versionFooter})l.ForeColor=muted;
  foreach(var b in new[]{theme,settings,mini,exitButton}){b.BackColor=baseColor;b.ForeColor=Ink();b.FlatAppearance.BorderColor=line;b.Invalidate();}
  foreach(var b in new[]{theme,settings,mini,exitButton})b.FlatAppearance.BorderSize=0;
   if(settingsPanel!=null){backButton.BackColor=baseColor;backButton.ForeColor=Ink();backButton.FlatAppearance.BorderColor=line;foreach(var b in new[]{autoSwitch,resultSwitch,startupSwitch,confirmManualSwitch})PaintSwitch(b);} exitButton.FlatAppearance.MouseOverBackColor=dark?Color.FromArgb(78,35,45):Color.FromArgb(250,227,233);
  apps.BackColor=baseColor;apps.ForeColor=Ink();
  clean.BackColor=Color.FromArgb(199,29,59);clean.ForeColor=Color.White;clean.FlatAppearance.BorderSize=0;
 }
 void DrawIcon(Graphics g,Rectangle r,int kind){
  g.SmoothingMode=SmoothingMode.AntiAlias;float x=r.Width/2f,y=r.Height/2f;
  using(var pen=new Pen(Ink(),1.6F)){
   pen.StartCap=pen.EndCap=LineCap.Round;pen.LineJoin=LineJoin.Round;
   if(kind==2){g.DrawLine(pen,x-5,y,x+5,y);return;}
   if(kind==3){g.DrawLine(pen,x-4,y-4,x+4,y+4);g.DrawLine(pen,x+4,y-4,x-4,y+4);return;}
   if(kind==1){
    var pts=new PointF[32];for(int j=0;j<32;j++){double a=(j-1)*Math.PI/16;float d=j%4==0||j%4==3?6:8;pts[j]=new PointF(x+(float)Math.Cos(a)*d,y+(float)Math.Sin(a)*d);}
    g.DrawPolygon(pen,pts);g.DrawEllipse(pen,x-3,y-3,6,6);
   }else if(dark){
    g.DrawEllipse(pen,x-3.5f,y-3.5f,7,7);for(int j=0;j<8;j++){double a=j*Math.PI/4;g.DrawLine(pen,x+(float)Math.Cos(a)*6,y+(float)Math.Sin(a)*6,x+(float)Math.Cos(a)*8,y+(float)Math.Sin(a)*8);}
   }else using(var path=new GraphicsPath()){
    path.AddBezier(x+7,y+3,x-7,y+11,x-12,y-3,x-1,y-8);path.AddBezier(x-1,y-8,x-5,y-2,x+1,y+5,x+7,y+3);g.DrawPath(pen,path);
   }
  }
 }
 void RestoreFromTray(){if(!Visible)Show();if(WindowState==FormWindowState.Minimized)WindowState=FormWindowState.Normal;Activate();}
 void InitializeTray(){
  trayMenu=new ContextMenuStrip();
  trayMenu.Items.Add("Open NeatRAM",null,delegate{RestoreFromTray();});
  trayMenu.Items.Add("Exit NeatRAM",null,delegate{exitRequested=true;try{Close();}finally{exitRequested=false;}});
  tray=new NotifyIcon(){Icon=appIcon??SystemIcons.Application,Text="NeatRAM - reading physical memory",ContextMenuStrip=trayMenu};
  tray.MouseClick+=delegate(object o,MouseEventArgs e){if(e.Button==MouseButtons.Left)RestoreFromTray();};
 }
 static Icon RenderTrayNumber(int usage){
  using(var bitmap=new Bitmap(32,32,System.Drawing.Imaging.PixelFormat.Format32bppArgb))
  using(var g=Graphics.FromImage(bitmap))
  using(var bg=new SolidBrush(Color.FromArgb(187,25,57)))
  using(var white=new SolidBrush(Color.White))
  using(var font=new Font("Segoe UI",usage>=100?13.5F:21F,FontStyle.Bold,GraphicsUnit.Pixel))
  using(var format=new StringFormat(){Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center}){
   g.Clear(Color.Transparent);g.FillRectangle(bg,1,1,30,30);
   g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
   g.DrawString(usage<0?"-":usage.ToString(System.Globalization.CultureInfo.InvariantCulture),font,white,new RectangleF(0,0,32,31),format);
   IntPtr h=bitmap.GetHicon();try{return (Icon)System.Drawing.Icon.FromHandle(h).Clone();}finally{DestroyIcon(h);}
  }
 }
 static Icon TrayArtFor(int usage){
  using(var stream=typeof(NeatForm).Assembly.GetManifestResourceStream("TrayNumbers")){
   if(stream==null)return RenderTrayNumber(usage);
   using(var reader=new BinaryReader(stream)){
    stream.Position=(usage+1)*8;
    int offset=reader.ReadInt32(), length=reader.ReadInt32();
    stream.Position=offset;
    using(var data=new MemoryStream(reader.ReadBytes(length),false)){return new Icon(data);}
   }
  }
 }
 void UpdateTray(int usage){
  if(tray==null||trayValue==usage)return;
  var next=TrayArtFor(usage);
  try{tray.Icon=next;}
  catch{next.Dispose();throw;}
  if(trayNumber!=null)trayNumber.Dispose();trayNumber=next;trayValue=usage;
  tray.Text=usage<0?"NeatRAM - Physical Memory unavailable":"NeatRAM - Physical Memory: "+usage+"%";
 }
  sealed class AutoGate {
  bool latched; DateTime next=DateTime.MinValue;
  public bool ShouldRun(int level,int limit,bool allowed,DateTime now){
   if(level<limit-3)latched=false;
   if(!allowed||level<limit||latched||now<next)return false;
   latched=true;next=now.AddMinutes(5);return true;
  }
 }
 void AutoSwitchChanged(object sender,EventArgs args){
  if(!autoSwitch.Checked){autoArmed=false;PaintSwitch(autoSwitch);return;}
  if(confirming)return;
  autoArmed=false;confirming=true;
  DialogResult decision=DialogResult.Cancel;
  try{
   decision=testMode?(testConsent==null?DialogResult.Cancel:testConsent()):MessageBox.Show(this,
    "Enable Auto-clean for all eligible open apps at "+threshold+"% RAM usage?\r\n\r\nApps stay open, but may briefly slow down. Windows services and protected apps are skipped.\r\n\r\nThis stays enabled until you switch it off or close NeatRAM.",
    "Auto-clean: All open apps",MessageBoxButtons.OKCancel,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2);
  }finally{confirming=false;}
  if(decision!=DialogResult.OK){autoSwitch.Checked=false;return;}
  autoArmed=true;PaintSwitch(autoSwitch);
 }
 static bool IsExcluded(string name){return Excluded.Contains(name)||name.StartsWith("NeatRAM",StringComparison.OrdinalIgnoreCase)||StringComparer.OrdinalIgnoreCase.Equals(name,"explorer")||StringComparer.OrdinalIgnoreCase.Equals(name,"SystemSettings");}
 static BatchResult AutoTrim(IEnumerable<Choice> targets,Func<Choice,bool> eligible){return TrimBatch(targets,x=>x.Id>AppPidLimit&&!IsExcluded(x.Name)&&eligible(x));}
 async void AutoRead(int level){
  if(!autoGate.ShouldRun(level,threshold,!testMode&&autoArmed&&!busy&&!confirming&&!apps.DroppedDown,DateTime.UtcNow))return;
  busy=true;EnableClean();ReleaseFollow();
  try{
   var stats=await System.Threading.Tasks.Task.Run(()=>AutoTrim(ScanApps(),StillAnOpenApp));
   result.Text=stats.Done==0&&stats.Skipped==0?"Auto-clean: no eligible open apps.":"Auto-clean: "+stats.Done+" trimmed, "+stats.Skipped+" skipped. "+(showDetails&&stats.Done>0?Summary(stats.Before,stats.After)+".":"");
  }catch(Exception){result.Text="Auto-clean stopped; some apps may have been trimmed.";}
  finally{busy=false;EnableClean();}
 }
 void ReadRAM(bool renderWindow=true,bool checkAuto=false){
  Mem m;if(!GetMem(out m)){if(!renderWindow){UpdateTray(-1);return;}amount.Text="Unavailable";metric.Text="Windows did not return a RAM reading.";fill.Width=0;UpdateTray(-1);return;}
  var n=Math.Min(100u,m.load);UpdateTray((int)n);if(checkAuto)AutoRead((int)n);if(!renderWindow)return;string usage=n.ToString()+"%";string capacity=GiB(m.available)+" available of "+GiB(m.total);
  if(amount.Text!=usage)amount.Text=usage;
  if(metric.Text!=capacity)metric.Text=capacity;
  int width=(int)(track.Width*n/100);if(fill.Width!=width)fill.Width=width;
 }
 delegate bool WindowVisitor(IntPtr hwnd, IntPtr data);
 [DllImport("user32.dll")] static extern bool EnumWindows(WindowVisitor visitor,IntPtr data);
 [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
 [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd,out int pid);
 static IEnumerable<int> WindowProcessIds(){
  var ids=new HashSet<int>();
  if(!EnumWindows(delegate(IntPtr hwnd,IntPtr data){int id;if(IsWindowVisible(hwnd)&&GetWindowThreadProcessId(hwnd,out id)!=0)ids.Add(id);return true;},IntPtr.Zero)){
   foreach(var p in Process.GetProcesses())using(p)ids.Add(p.Id);
  }
  return ids;
 }
 static List<Choice> ScanApps(){
  var list=new List<Choice>();int mine=Process.GetCurrentProcess().SessionId;
  int shared=Process.GetCurrentProcess().Id;
  foreach(int id in WindowProcessIds()){
   try{using(var p=Process.GetProcessById(id)){
    if(p.Id<=AppPidLimit||p.Id==shared||p.SessionId!=mine||IsExcluded(p.ProcessName)||p.MainWindowHandle==IntPtr.Zero)continue;
    list.Add(new Choice(p.Id,p.StartTime.ToUniversalTime().ToFileTimeUtc(),p.ProcessName));
   }}catch(ArgumentException){}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
  }
  list.Sort((a,b)=>{int n=StringComparer.OrdinalIgnoreCase.Compare(a.Name,b.Name);return n==0?a.Id.CompareTo(b.Id):n;});
    return list;
 }
 void LoadApps(){
  var previous=apps.SelectedItem as Choice;
  var list=ScanApps();
  if(list.Count>0)list.Insert(0,new Choice(0,0,"All open apps"));
  bool same=list.Count==apps.Items.Count;
  if(same)for(int i=0;i<list.Count;i++){var old=apps.Items[i] as Choice;if(old==null||old.Id!=list[i].Id||old.Born!=list[i].Born){same=false;break;}}
  if(same)return;
  apps.BeginUpdate();try{apps.Items.Clear();foreach(var a in list){int i=apps.Items.Add(a);if(previous!=null&&previous.Id==a.Id&&previous.Born==a.Born)apps.SelectedIndex=i;}}
  finally{apps.EndUpdate();}EnableClean();
  if(apps.Items.Count==0)result.Text="No open app windows found. Reopen the list.";
  else if(apps.SelectedIndex<0)result.Text="Select an app to begin.";
 }
 void EnableClean(){clean.Enabled=!busy&&apps.SelectedItem is Choice;}
 void ManualConsentChanged(object sender,EventArgs args){
  if(resettingManualConsent)return;
  if(confirmManualSwitch.Checked){
   confirming=true;
   DialogResult decision=DialogResult.Cancel;
   try{
    decision=testMode?(testConsent==null?DialogResult.Cancel:testConsent()):MessageBox.Show(this,
      "Skip future Clean RAM alerts?\r\n\r\nI understand that Clean RAM will start immediately for the selected app or All open apps. Apps stay open, but they may briefly slow down.\r\n\r\nYou can turn alerts back on in Settings. Auto-clean still has its own confirmation.",
      "Skip cleanup confirmation",MessageBoxButtons.OKCancel,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2);
   }finally{confirming=false;}
   if(decision!=DialogResult.OK){
    resettingManualConsent=true;
    try{confirmManualSwitch.Checked=false;}
    finally{resettingManualConsent=false;}
   }
  }
  confirmManual=!confirmManualSwitch.Checked;
  PaintSwitch(confirmManualSwitch);SavePreferences();
 }
 bool ConfirmManual(string message,string title){
  if(!confirmManual)return true;
  confirming=true;
  try{return (testMode?(testConsent==null?DialogResult.Cancel:testConsent()):MessageBox.Show(this,message,title,MessageBoxButtons.OKCancel,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2))==DialogResult.OK;}
  finally{confirming=false;}
 }
 void RequestClean(){
  var a=apps.SelectedItem as Choice;if(a==null||busy)return; if(a.Id==0){RequestBatch();return;}
  if(!ConfirmManual("Trim RAM for "+a.Name+" only? The app stays open but may briefly slow down.","Clean RAM"))return;
  busy=true;EnableClean();
  try{
   ReleaseFollow();var d=CleanOne(a);
   if(!showDetails){result.Text="Cleanup completed.";ReadRAM();return;}
   result.Text=Summary(d.Item1,d.Item2)+" now. Checking again in 15s.";
   var h=OpenProcess(Query,false,a.Id);
   if(h!=IntPtr.Zero){if(CheckIdentity(h,a)){checkHandle=h;beforeFollow=d.Item1;followAt=DateTime.UtcNow.AddSeconds(15);}else CloseHandle(h);}
   if(checkHandle==IntPtr.Zero)result.Text=Summary(d.Item1,d.Item2)+" now. No follow-up reading.";
   ReadRAM();
  }catch(Exception e){result.Text="No clean completed. "+e.Message;}
  finally{busy=false;EnableClean();}
 }
 static string Summary(ulong first,ulong last){var delta=Delta(first,last);return delta==0?"No measured change":MiB((ulong)Math.Abs(delta))+(delta>0?" less":" more")+" in app RAM";}
 void Follow(){
  if(checkHandle==IntPtr.Zero||DateTime.UtcNow<followAt)return;
  try{result.Text=Summary(beforeFollow,Working(checkHandle))+" after 15s.";}catch{result.Text="The app is no longer available for the 15s reading.";}finally{ReleaseFollow();}
 }
 sealed class BatchResult { public int Done,Skipped; public ulong Before,After; }
 static BatchResult TrimBatch(IEnumerable<Choice> list,Func<Choice,bool> eligible){
  var r=new BatchResult();
  foreach(var x in list){
   try{
    if(!eligible(x)){r.Skipped++;continue;}
    var d=CleanOne(x);r.Before+=d.Item1;r.After+=d.Item2;r.Done++;
   }catch(InvalidOperationException){r.Skipped++;}catch(System.ComponentModel.Win32Exception){r.Skipped++;}
  }
  return r;
 }
 static bool StillAnOpenApp(Choice x){
  try{using(var p=Process.GetProcessById(x.Id)){return p.MainWindowHandle!=IntPtr.Zero&&p.SessionId==Process.GetCurrentProcess().SessionId&&!IsExcluded(p.ProcessName);}}
  catch(ArgumentException){return false;}catch(InvalidOperationException){return false;}catch(System.ComponentModel.Win32Exception){return false;}
 }
 async void RequestBatch(){
  var targets=new List<Choice>();foreach(Choice x in apps.Items)if(x.Id>0)targets.Add(x);
  if(targets.Count==0){result.Text="No eligible open apps.";return;}
  busy=true;EnableClean();apps.Enabled=false;
  try{
   if(!ConfirmManual("Trim RAM for "+targets.Count+" listed open apps? Apps stay open but may briefly slow down. Windows services and protected apps are skipped.","Clean RAM - All open apps"))return;
   ReleaseFollow();result.Text="Trimming listed apps...";
   var stats=await System.Threading.Tasks.Task.Run(()=>TrimBatch(targets,StillAnOpenApp));
   result.Text=stats.Done+" trimmed, "+stats.Skipped+" skipped. "+(showDetails&&stats.Done>0?Summary(stats.Before,stats.After)+" immediately.":"");
   ReadRAM();
  }catch(Exception){result.Text="Batch stopped. Some apps may already have been trimmed.";}
  finally{busy=false;apps.Enabled=true;EnableClean();}
 }
 void ReleaseFollow(){if(checkHandle!=IntPtr.Zero){CloseHandle(checkHandle);checkHandle=IntPtr.Zero;}}
 const string StartupKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
 const string StartupName="NeatRAM - Clarence Apat";
 bool ReadStartup(){
  if(testMode)return mockedStartup;
  try{using(var key=Microsoft.Win32.Registry.CurrentUser.OpenSubKey(StartupKey))return key!=null&&key.GetValue(StartupName) is string;}
  catch(System.Security.SecurityException){return false;}catch(UnauthorizedAccessException){return false;}
 }
 void StartupChanged(object sender,EventArgs args){
  if(resettingStartup)return;
  try{
   if(testMode){mockedStartup=startupSwitch.Checked;}
   else if(startupSwitch.Checked){
    using(var key=Microsoft.Win32.Registry.CurrentUser.CreateSubKey(StartupKey)){
     if(key==null)throw new IOException("Startup settings unavailable.");
     key.SetValue(StartupName,"\""+Application.ExecutablePath+"\" --startup",Microsoft.Win32.RegistryValueKind.String);
    }
   }else{
    using(var key=Microsoft.Win32.Registry.CurrentUser.OpenSubKey(StartupKey,true))if(key!=null)key.DeleteValue(StartupName,false);
   }
  }catch(Exception){
   resettingStartup=true;
   try{startupSwitch.Checked=ReadStartup();}
   finally{resettingStartup=false;}
   MessageBox.Show(this,"Windows did not allow the startup setting to change.","Start with Windows",MessageBoxButtons.OK,MessageBoxIcon.Warning);
  }
  PaintSwitch(startupSwitch);
 }
 void MountLazyPanel(Panel p){
   using(var g=CreateGraphics()){float x=g.DpiX/96F,y=g.DpiY/96F;if(x!=1F||y!=1F)p.Scale(new SizeF(x,y));}
   Controls.Add(p);
 }
 void EnsureSettings(){
   if(settingsPanel!=null)return;
  settingsPanel=new Panel(){Location=new Point(0,43),Size=new Size(280,358),Visible=false};

  LabelAt(settingsPanel,"Settings",13,10,180,27,13,true);
  aboutButton=ButtonAt("About",194,10,73,27);settingsPanel.Controls.Add(aboutButton);aboutButton.Click+=delegate{ShowAbout(true);};
    autoSwitch=AddToggle("Auto-clean at threshold","Apps may briefly slow down.",57,false);
  LabelAt(settingsPanel,"RAM threshold (%)",13,104,175,20,9,true);
  thresholdInput=new NumericUpDown(){Minimum=60,Maximum=90,Value=threshold,Location=new Point(207,101),Size=new Size(60,24),AccessibleName="RAM threshold percent"};
    settingsPanel.Controls.Add(thresholdInput);
  autoTarget=LabelAt(settingsPanel,"Target: All eligible open apps",13,128,254,20,8.5F,true);
  autoTarget.AutoEllipsis=true;
  thresholdInput.ValueChanged+=delegate{threshold=(int)thresholdInput.Value;SavePreferences();};
  confirmManualSwitch=AddToggle("Skip cleanup confirmation","Manual Clean RAM starts right away.",211,!confirmManual);
  confirmManualSwitch.CheckedChanged+=ManualConsentChanged;
  resultSwitch=AddToggle("Show cleanup results","Show before-and-after details.",156,showDetails);
   
  autoSwitch.CheckedChanged+=AutoSwitchChanged;
  resultSwitch.CheckedChanged+=delegate{showDetails=resultSwitch.Checked;if(!showDetails)ReleaseFollow();PaintSwitch(resultSwitch);SavePreferences();};







   
    startupSwitch=AddToggle("Start with Windows","Sign in to tray. X keeps it running.",267,ReadStartup());
  startupSwitch.CheckedChanged+=StartupChanged;
  backButton=ButtonAt("Back to NeatRAM",13,318,254,30);settingsPanel.Controls.Add(backButton);backButton.Click+=delegate{ShowSettings();};

   MountLazyPanel(settingsPanel);
   PaintTheme();
 }
 void EnsureAbout(){
   if(aboutPanel!=null)return;
  aboutPanel=new Panel(){Location=new Point(0,43),Size=new Size(280,370),Visible=false,AccessibleName="About NeatRAM"};

  LabelAt(aboutPanel,"About",13,10,246,24,13,true);
  var mark=new Panel(){Location=new Point(14,46),Size=new Size(35,35)};
  mark.Paint+=delegate(object o,PaintEventArgs e){if(appIcon!=null)e.Graphics.DrawIcon(appIcon,new Rectangle(0,0,mark.Width,mark.Height));};aboutPanel.Controls.Add(mark);
  LabelAt(aboutPanel,"NeatRAM",59,44,204,24,14,true);
  aboutVersion=LabelAt(aboutPanel,"Version 1.4 \u2022 Windows 64-bit",59,69,204,34,8.5F,false);
  aboutAuthor=LabelAt(aboutPanel,"Author: Clarence Apat",59,103,204,20,9,true);
  LabelAt(aboutPanel,"What it does",13,134,254,20,10,true);
    LabelAt(aboutPanel,"See live RAM usage in the system tray.\r\nClick Clean RAM to free up memory without closing your apps.",13,155,254,60,8.5F,false).Name="WhatItDoesCopy";
    LabelAt(aboutPanel,"How it helps",13,220,254,20,10,true);
  LabelAt(aboutPanel,"Make more RAM available right away for other apps.",13,243,254,42,8.5F,false);
  LabelAt(aboutPanel,"Auto-clean runs only after you turn it on and confirm your threshold.",13,291,254,30,8.5F,false);
    licenseButton=ButtonAt("License",13,329,84,30);aboutPanel.Controls.Add(licenseButton);
  licenseButton.Click+=delegate{MessageBox.Show(this,AppLicense,"NeatRAM License",MessageBoxButtons.OK,MessageBoxIcon.Information);};
 
  aboutBack=ButtonAt("Back to Settings",107,329,160,30);aboutPanel.Controls.Add(aboutBack);aboutBack.Click+=delegate{ShowAbout(false);};
   MountLazyPanel(aboutPanel); PaintTheme();
 }
 static void StartInTray(NeatForm f){f.Shown+=delegate{f.WindowState=FormWindowState.Minimized;};}
 void ShowAbout(bool show){
  if(show){EnsureAbout();settingsPanel.Hide();ClientSize=new Size(ClientSize.Width,aboutPanel.Top+aboutPanel.Height);aboutPanel.Show();aboutPanel.BringToFront();aboutBack.Focus();}
  else{aboutPanel.Hide();ClientSize=new Size(ClientSize.Width,settingsPanel.Top+settingsPanel.Height);settingsPanel.Show();settingsPanel.BringToFront();aboutButton.Focus();}
 }
 void ShowSettings(){
  EnsureSettings();bool show=!settingsPanel.Visible;
  if(show){mainHeight=ClientSize.Height;ClientSize=new Size(ClientSize.Width,settingsPanel.Top+settingsPanel.Height);settingsPanel.Show();settingsPanel.BringToFront();backButton.Focus();}
  else {settingsPanel.Hide();if(mainHeight>0)ClientSize=new Size(ClientSize.Width,mainHeight);settings.Focus();}
  foreach(Control c in new Control[]{card,pick,hint,apps,clean,result,versionFooter})c.Visible=!show;
 }

 sealed class TrayStartup : ApplicationContext {
  readonly System.Windows.Forms.Timer timer;
  readonly bool test;
  NotifyIcon icon; Icon number;
  ContextMenuStrip menu;
  int level=-2;
  bool disposed;
  public TrayStartup(bool testMode) {
   test=testMode;
   icon=new NotifyIcon();
   icon.MouseClick+=delegate(object sender,MouseEventArgs e){
    if(e.Button==MouseButtons.Left)ShowMain();
    else if(e.Button==MouseButtons.Right)ShowMenu();
   };
   Refresh();
   icon.Visible=true;
   timer=new System.Windows.Forms.Timer(){Interval=6000};
   timer.Tick+=delegate{Refresh();}; timer.Start();
  }
  void Refresh() {
   Mem m; int v=GetMem(out m)?(int)Math.Min(100u,m.load):-1;
   if(v==level)return;
   var next=TrayArtFor(v);
   try{icon.Icon=next;}catch{next.Dispose();throw;}
   if(number!=null)number.Dispose();
   number=next;level=v;
   icon.Text=v<0?"NeatRAM - Physical Memory unavailable":"NeatRAM - Physical Memory: "+v+"%";
  }
  void ShowMenu(){
   if(menu==null){
    menu=new ContextMenuStrip();
    menu.Items.Add("Open NeatRAM",null,delegate{ShowMain();});
    menu.Items.Add("Exit NeatRAM",null,delegate{ExitThread();});
   }
   menu.Show(Cursor.Position);
  }
  void ShowMain(){
   if(MainForm!=null)return;
   var f=new NeatForm(test);MainForm=f; f.Show();f.Activate();
   DropTray();
  }
  void DropTray(){
   if(disposed)return;disposed=true;timer.Dispose();
   icon.Visible=false;icon.Dispose();icon=null;
   if(number!=null){number.Dispose();number=null;}
   if(menu!=null){menu.Dispose();menu=null;}
  }
  protected override void Dispose(bool disposing){if(disposing)DropTray();base.Dispose(disposing);}
  public bool Smoke(){
   if(MainForm!=null||!icon.Visible||number==null||!timer.Enabled)return false;
   ShowMain();Application.DoEvents();var f=MainForm as NeatForm;
   return f!=null&&f.Visible&&f.tray.Visible&&f.amount.Text.EndsWith("%")&&!f.autoArmed&&disposed&&icon==null;
  }
 }
 [STAThread] static int Main(string[] args){
  Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
  if(args.Length==1&&args[0]=="--startup"){using(var ctx=new TrayStartup(false)){Application.Run(ctx);}return 0;}
  using(var f=new NeatForm(false)){if(args.Length==1&&args[0]=="--about") f.Shown+=delegate{f.ShowSettings();f.ShowAbout(true);};Application.Run(f);}
  return 0;
 }
}