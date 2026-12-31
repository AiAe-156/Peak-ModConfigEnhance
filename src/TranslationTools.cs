#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using ModConfigEnhance.Overview;
using static ModConfigEnhance.Overview.OverviewUi;

namespace ModConfigEnhance;

internal static class TranslationTools
{
    private static string T(string en,string cn,string tw)=>Loc.T(en,cn,tw);
    private static string Cancel=>T("Cancel","取消","取消");
    private static string ApplyLabel=>T("Apply","应用","套用");
    private static string Organize=>T("Organize","整理翻译","整理翻譯");
    private static string Folder=>T("Open folder","打开目录","開啟目錄");
    private static string Export=>T("Export texts","导出翻译","匯出翻譯");
    private static string Language=>Loc.SelectedLanguageGroup?.Key??Loc.FollowStem();

    internal static Button ActionButton(RectTransform parent,string title,float x,float y,float width,float height,Action clicked,bool accent=false)
    {
        bool toolbar=parent.name=="MCE_ToolbarCollapsible";
        Color normal=new Color(.145f,.235f,.325f,.94f);
        Color action=new Color(.165f,.425f,.64f,1);
        var button=FlatListRow.Create(parent,()=>Guard(clicked),width,height,accent?action:normal);
        var surface=button.GetComponent<Image>();
        if(toolbar)
            TranslationToolbarPalette.Apply(surface,accent?TranslationToolbarPalette.Part.Primary:TranslationToolbarPalette.Part.Secondary);
        else if(parent.name!="MCE_TranslationFold")
            ModConfigSidebarWidgets.Tint(surface,surface.color,accent?new Color(.31f,.225f,.52f):new Color(.184f,.15f,.29f));
        button.name="MCE_TranslationAction";
        if(toolbar)ModConfigPaperStyle.Apply(surface,4);else ModConfigSidebarWidgets.ApplyRounded(surface,5);
        var rect=(RectTransform)button.transform;
        Place(rect,x,y,width,height);
        bool menu=title.EndsWith(" ▾",StringComparison.Ordinal);
        bool next=title.EndsWith("›",StringComparison.Ordinal);
        bool prev=title=="‹";
        if(menu||next||prev)
        {
            title=title.Substring(0,title.Length-1).TrimEnd();
            var arrow=TranslationArrow.Draw(rect,title.Length==0,menu?10:9);
            if(!menu)arrow.localRotation=Quaternion.Euler(0,0,prev?-90:90);
        }
        var text=Text(rect,title,18);
        if(toolbar)
        {
            TranslationToolbarPalette.Apply(text,TranslationToolbarPalette.Part.Text);
            var shadow=text.GetComponent<Shadow>()??text.gameObject.AddComponent<Shadow>();
            shadow.effectDistance=new Vector2(0,-1);
            shadow.effectColor=new Color(.035f,.04f,.065f,.47f);
        }
        Fill(text.rectTransform); text.margin=new Vector4(5,0,menu||next?22:5,0);
        text.alignment=TextAlignmentOptions.Center;
        text.enableAutoSizing=true;text.fontSizeMin=11;text.fontSizeMax=toolbar?16:18;
        text.overflowMode=TextOverflowModes.Ellipsis;
        GamepadSupport.MarkSelectable(button.gameObject,null,null);
        return button;
    }
    private static void Guard(Action action)
    {
        try{action();}
        catch(Exception e){Plugin.Log.LogWarning("[Translation] "+e);ModConfigTranslationExport.Notify(e.Message,true);}
    }
    private static TextMeshProUGUI Caption(RectTransform parent,string title,float y,float height=34,float size=20)
    {
        var text=Text(parent,title,size);
        Place(text.rectTransform,22,y,parent.rect.width-44,height);
        text.alignment=TextAlignmentOptions.MidlineLeft;
        text.textWrappingMode=TextWrappingModes.Normal; text.overflowMode=TextOverflowModes.Ellipsis;
        return text;
    }
    private static void Close()=>WindowPopover.TryCloseTop();
    private static readonly Color Ice=new Color(.55f,.83f,.95f);
    private static readonly Color Wheat=new Color(.99f,.81f,.47f);
    private static readonly Color Subdued=new Color(.71f,.8f,.84f);
    private static Image Plate(RectTransform parent,string name,float x,float y,float w,float h,Color tint,float radius=5)
    {
        var area=Rect(name,parent);
        Place(area,x,y,w,h);
        var image=area.gameObject.AddComponent<Image>();
        if(radius>0)ModConfigSidebarWidgets.ApplyRounded(image,radius);
        image.color=tint; image.raycastTarget=false;
        return image;
    }
    private static void Stroke(RectTransform parent,Vector2 a,Vector2 b,float thickness,Color color)
    {
        var line=Plate(parent,"Stroke",0,0,(b-a).magnitude,thickness,color,0).rectTransform;
        line.pivot=new Vector2(.5f,.5f);
        line.anchoredPosition=new Vector2((a.x+b.x)/2,-(a.y+b.y)/2);
        line.localRotation=Quaternion.Euler(0,0,Mathf.Atan2(a.y-b.y,b.x-a.x)*Mathf.Rad2Deg);
    }

    private static TMP_Text Label(RectTransform parent,string value,float x,float y,float w,float h,float size,Color color,
        TextAlignmentOptions alignment=TextAlignmentOptions.MidlineLeft)
    {
        var label=Text(parent,value,size);
        Place(label.rectTransform,x,y,w,h);
        label.color=color;label.alignment=alignment;
        label.enableAutoSizing=true;label.fontSizeMax=size;label.fontSizeMin=Mathf.Min(size,13);
        label.overflowMode=TextOverflowModes.Ellipsis;
        return label;
    }

    private static RectTransform Dialog(RectTransform host,string title,float height,bool compact=false)
    {
        var opener=EventSystem.current?.currentSelectedGameObject?.transform as RectTransform;
        var previous=host.GetComponentInChildren<TranslationFocus>();
        if(previous!=null)opener=previous.Anchor;
        var shade=Rect("TranslationDialog",host);Fill(shade);
        shade.gameObject.AddComponent<Image>().color=new Color(0,0,0,.54f);
        WindowPopover.Adopt(host,shade);
        shade.gameObject.AddComponent<TranslationFocus>().Anchor=opener;
        var panel=Rect("TranslationPanel",shade);
        PublicationNavigation.AttachBoundary(panel);
        panel.anchorMin=panel.anchorMax=panel.pivot=new Vector2(.5f,.5f);
        float w=Mathf.Min(compact?516:582,host.rect.width-32);
        panel.sizeDelta=new Vector2(w,height);
        var bg=panel.gameObject.AddComponent<Image>();
        bg.color=ModConfigLook.Surface(new Color(.066f,.118f,.174f,.99f));
        ModConfigPaperStyle.Apply(bg,9);
        var header=Plate(panel,"Heading",2,2,w-4,54,ModConfigLook.Surface(new Color(.104f,.205f,.306f,.99f)),7);
        ModConfigPaperStyle.Apply(header,7);
        Plate(panel,"TitleMarker",17,17,4,24,Wheat,1);
        Label(panel,title,31,8,compact?w-264:w-92,42,23,ModConfigLook.Cream);
        var exit=ActionButton(panel,"",w-48,13,32,32,Close);
        Stroke((RectTransform)exit.transform,new(10,10),new(22,22),2.2f,ModConfigLook.Cream);
        Stroke((RectTransform)exit.transform,new(10,22),new(22,10),2.2f,ModConfigLook.Cream);
        EventSystem.current?.SetSelectedGameObject(exit.gameObject);
        return panel;
    }
    private static void Menu(RectTransform host,RectTransform anchor,string title,params (string,Action)[] items)
    {
        WindowPopover.Menu(host,anchor,title,items.Select((item,i)=>(item.Item1,i.ToString())).ToList(),"",choice=>Guard(items[int.Parse(choice)].Item2));
    }
    private static void Open(string path)
    {
        Directory.CreateDirectory(path);
        Application.OpenURL(new Uri(Path.GetFullPath(path)).AbsoluteUri);
    }
    internal static Button[] Toolbar(RectTransform host,RectTransform body,float width,float h,float gap,Action<bool> selection)
    {
        float w=(width-2*gap-12)/3f;
        var buttons=new Button[6];
        Button Tool(int slot,string key,string label,Action clicked)
        {
            var button=ActionButton(body,label,6+slot%3*(w+gap),slot/3*(h+gap),w,h,clicked,slot<3);
            button.gameObject.AddComponent<ModConfigSidebarWidgets.TipTarget>().Key=key;
            return buttons[slot]=button;
        }
        RectTransform? export=null,folder=null;
        void ExportMenu()=>Menu(host,export!,Export,
            (T("Missing translations","补充翻译","補充翻譯"),()=>ModConfigTranslationExport.Run(true)),
            (T("All originals","全部原文","全部原文"),()=>ModConfigTranslationExport.Run(false)),
            (T("Current dictionary","当前译文","目前譯文"),()=>{
                var group=Loc.ParseGroup(Language);
                Directory.CreateDirectory(Loc.ExportDirectory);
                string path=Path.Combine(Loc.ExportDirectory,"Translated_"+Language+"_"+DateTime.Now.ToString("yyyyMMdd_HHmmss_fff")+".txt");
                File.WriteAllText(path,Loc.DictionaryText(group));
                ModConfigTranslationExport.Notify(path);
            }),
            ((ModConfigSidebarWidgets.ExportSelectedOnly?"✓ ":"")+Loc.Get("EXPORT_SELECTED"),()=>{
                ModConfigSidebarWidgets.ExportSelectedOnly=!ModConfigSidebarWidgets.ExportSelectedOnly;
                selection(ModConfigSidebarWidgets.ExportSelectedOnly);
            }));
        export=(RectTransform)Tool(0,"TIP_TOOLS_EXPORT",Export+" ▾",ExportMenu).transform;
        Tool(1,"TIP_TOOLS_IMPORT",T("Import texts","导入翻译","匯入翻譯"),Import);
        Tool(2,"TIP_TOOLS_ORGANIZE",Organize,()=>Review(host,Language));
        Tool(3,"TIP_TOGGLE_ORIG_V2","",Loc.ToggleOriginal);
        Tool(4,"TIP_RELOAD_V2",Loc.Get("BTN_RELOAD"),()=>{
            Loc.ReloadTools();ModConfigTranslationExport.Notify(Loc.Get("NOTICE_RELOADED_V2"));
        });
        folder=(RectTransform)Tool(5,"TIP_TOOLS_FOLDER",Folder+" ▾",()=>Menu(host,folder!,Folder,
            (T("Language files","语言目录","語言目錄"),()=>Open(Loc.LanguageDirectory)),
            (T("Exports","导出目录","匯出目錄"),()=>Open(Loc.ExportDirectory)),
            (T("Backups","备份目录","備份目錄"),()=>Open(Path.Combine(Loc.LanguageDirectory,"_backup"))),
            (T("Archives","整理归档","整理歸檔"),()=>Open(Path.Combine(Loc.LanguageDirectory,"_archive"))))).transform;
        var captions=buttons.Select(b=>b.GetComponentInChildren<TMP_Text>(true)).ToArray();
        var refresh=body.gameObject.AddComponent<TranslationCaptions>();
        refresh.Refresh=()=>{
            string[] labels={Export,T("Import texts","导入翻译","匯入翻譯"),Organize,
                Loc.Get(Loc.ShowingOriginal?"BTN_SHOW_TRANSLATED":"BTN_SHOW_ORIGINAL"),Loc.Get("BTN_RELOAD"),Folder};
            for(int i=0;i<labels.Length;i++)captions[i].text=labels[i];
        };
        refresh.Refresh();
        return buttons;
    }

    private static void Import()
    {
        Directory.CreateDirectory(Loc.ExportDirectory);
        if(!IntroductionFilePicker.TrySelect("translation",out var path,Loc.ExportDirectory))
            throw new IOException(T("File picker unavailable","无法打开文件选择器","無法開啟檔案選擇器"));
        if(string.IsNullOrEmpty(path))return;
        var changes=new Dictionary<string,string>(StringComparer.Ordinal);
        foreach(var raw in File.ReadLines(path!))
        {
            if(raw.StartsWith("//")||raw.StartsWith("#"))continue;
            int sep=Loc.FindUnescapedEquals(raw);
            if(sep<=0)continue;
            string key=Loc.Unescape(raw.Substring(0,sep)).Trim(),value=Loc.Unescape(raw.Substring(sep+1));
            if(key.Length==0||string.IsNullOrWhiteSpace(value)||value==key)continue;
            if(Loc.TryStripTermPrefix(key,out var id)&&Loc.Terms.Any(t=>t.Key==id&&t.English==value))continue;
            changes[key]=value;
        }
        foreach(var pair in Loc.NamePairs())
        {
            if(changes.TryGetValue(pair.Raw,out var raw)&&!changes.ContainsKey(pair.Label))changes[pair.Label]=raw;
            else if(changes.TryGetValue(pair.Label,out var label)&&!changes.ContainsKey(pair.Raw))changes[pair.Raw]=label;
        }
        if(!Loc.WriteTranslations(changes,out string error))throw new IOException(error);
        ModConfigTranslationExport.Notify(T("Imported","已导入","已匯入")+" · "+changes.Count);
    }

    private static void Review(RectTransform host,string key)
    {
        var group=Loc.ParseGroup(key);
        var files=Loc.WritableLayers(group);
        var selected=new HashSet<string>(files,StringComparer.OrdinalIgnoreCase);
        var plan=new Loc.MergePlan(group,selected);
        int page=0,mode=0;
        string? refocusFile=null;
        void Draw()
        {
            int first=page*4,visible=Mathf.Clamp(files.Count-first,1,4);
            bool pages=files.Count>4,conflict=plan.Conflicts.Count!=0;
            float rowsTop=100,rowsBottom=rowsTop+visible*41;
            float resultY=rowsBottom+10;
            float footerY=resultY+52+(conflict?44:0);
            var p=Dialog(host,Organize,footerY+64,true);
            float width=p.rect.width,x=16,w=width-2*x;
            RectTransform? language=null;
            language=(RectTransform)ActionButton(p,group.DisplayOrStem+"  ▾",width-211,12,153,34,()=>WindowPopover.Menu(p,language!,Organize,
                Loc.Scan().Select(g=>(g.DisplayOrStem,g.Key)).ToList(),key,k=>Guard(()=>Review(host,k)))).transform;
            Label(p,T("Translation files","语言文件","語言檔案"),x+5,63,w-135,30,17,Ice);
            if(pages)
            {
                ActionButton(p,"‹",width-135,65,29,26,()=>{page--;Draw();}).interactable=page>0;
                Label(p,(page+1)+" / "+((files.Count+3)/4),width-106,63,61,30,15,Subdued,TextAlignmentOptions.Center);
                ActionButton(p,"›",width-45,65,29,26,()=>{page++;Draw();}).interactable=first+4<files.Count;
            }
            else Label(p,T("Entries","词条数","詞條數"),width-142,63,111,30,15,Subdued,TextAlignmentOptions.MidlineRight);
            Plate(p,"FileList",x,rowsTop-3,w,visible*41+3,ModConfigLook.Surface(new Color(.035f,.075f,.126f,.9f)),6);
            if(files.Count==0)Label(p,T("No personal files","暂无个人语言文件","暫無個人語言檔案"),x+14,rowsTop,w-28,38,16,Subdued);
            for(int i=first;i<Math.Min(files.Count,first+4);i++)
            {
                string file=files[i];
                bool primary=Path.GetFileName(file).Equals(key+".txt",StringComparison.OrdinalIgnoreCase);
                bool on=selected.Contains(file);
                var row=ActionButton(p,"",x+3,rowsTop+41*(i-first),w-6,38,()=>{
                    if(!selected.Remove(file))selected.Add(file);
                    refocusFile=file;
                    plan=new Loc.MergePlan(group,selected);mode=0;Draw();
                });
                var r=(RectTransform)row.transform;
                row.GetComponent<Image>().color=new Color(.12f,.22f,.33f,on?.72f:.2f);
                row.interactable=!primary;
                if(refocusFile==file && row.interactable)
                {
                    refocusFile=null;
                    EventSystem.current?.SetSelectedGameObject(row.gameObject);
                }
                var box=Plate(r,"Check",12,10,18,18,on?Ice:Subdued,4);
                if(on)
                {
                    Color ink=new Color(.07f,.16f,.22f);
                    Stroke(r,new(15,19),new(20,23),2.5f,ink);
                    Stroke(r,new(18.7f,23),new(27,15),2.5f,ink);
                }
                else Plate(r,"Empty",14,12,14,14,new Color(.08f,.14f,.21f),3);
                Label(r,Path.GetFileName(file),43,0,w-160,38,17,on?ModConfigLook.Cream:Subdued);
                Label(r,plan.Counts[file].ToString("N0"),w-122,0,101,38,18,on?Ice:Subdued,TextAlignmentOptions.MidlineRight);
            }
            var result=Plate(p,"MergeSummary",x,resultY,w,43,ModConfigLook.Surface(new Color(.103f,.225f,.292f,.96f)),5).rectTransform;
            string[] labels={T("New entries","新增","新增"),T("Duplicates","重复","重複"),T("Conflicting entries","冲突","衝突")};
            int[] counts={plan.Added,plan.Duplicates,plan.Conflicts.Count};
            for(int i=0;i<3;i++)
            {
                float sw=w/3, sx=sw*i;
                if(i>0)Plate(result,"Divider",sx,11,1,21,new Color(.68f,.8f,.91f,.21f),0);
                Label(result,labels[i],sx+13,0,sw*.63f-10,43,16,Subdued);
                Label(result,counts[i].ToString("N0"),sx+sw*.60f,0,sw*.40f-13,43,20,
                    counts[i]==0?Subdued:i==0?new Color(.51f,.89f,.76f):Wheat,TextAlignmentOptions.MidlineRight);
            }
            if(conflict)
            {
                var titles=new[]{T("Keep displayed","保持当前译文","保留目前譯文"),T("Prefer base","优先基础文件","優先基礎檔案"),T("Prefer additions","优先补充分包","優先補充分包"),T("Custom","自定义","自訂")};
                RectTransform? select=null;
                select=(RectTransform)ActionButton(p,titles[mode]+"  ▾",x,resultY+51,w*.55f,34,()=>WindowPopover.Menu(p,select!,Organize,
                    titles.Take(3).Select((t,i)=>(t,i.ToString())).ToList(),mode.ToString(),v=>{mode=int.Parse(v);plan.Prefer(mode,group);Draw();})).transform;
                ActionButton(p,T("Review conflicts","查看冲突","檢視衝突")+"  ›",x+w*.55f+8,resultY+51,w*.45f-8,34,()=>{
                    mode=3;Conflict(host,plan.Conflicts,plan.Options,plan.Values,0,Draw);
                });
            }
            Plate(p,"Footer",2,footerY+1,width-4,61,ModConfigLook.Surface(new Color(.045f,.086f,.135f,.9f)),6);
            if(Loc.LastArchive(key)!=null)ActionButton(p,T("Undo","撤销整理","復原整理"),x,footerY+12,97,37,()=>{Loc.UndoMerge(key);Close();});
            ActionButton(p,Cancel,width-250,footerY+12,88,37,Close);
            ActionButton(p,T("Merge & apply","整理并应用","整理並套用"),width-152,footerY+12,136,37,()=>{
                plan.Commit(); Close();ModConfigTranslationExport.Notify(T("Merged","整理完成","整理完成"));
            },true).interactable=selected.Count>0;
        }
        Draw();
    }

    private static void Conflict(RectTransform host,List<string> keys,Dictionary<string,List<(string File,string Value)>> options,
        Dictionary<string,string> values,int index,Action done)
    {
        string key=keys[index];
        var p=Dialog(host,T("Translation","译文","譯文")+"  "+(index+1)+" / "+keys.Count,430);
        float w=p.rect.width-44;
        Plate(p,"Key",15,63,p.rect.width-30,53,ModConfigLook.Surface(new Color(.13f,.21f,.29f)),5);
        Caption(p,key,63,53,18);
        var field=Input(p,values[key],true);
        Place((RectTransform)field.transform,22,217,w,124);
        var list=options[key];
        int current=Math.Max(0,list.FindIndex(o=>o.Value==values[key]));
        var source=Caption(p,list[current].File,119,34,17);
        source.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal,w-155);
        var value=Caption(p,list[current].Value,152,60,17);
        ActionButton(p,T("Next source","切换来源","切換來源"),p.rect.width-166,117,144,34,()=>{
            current=(current+1)%list.Count;
            source.text=list[current].File;value.text=field.text=list[current].Value;
        });
        ActionButton(p,"‹",22,366,55,38,()=>{values[key]=field.text;Conflict(host,keys,options,values,index-1,done);}).interactable=index>0;
        ActionButton(p,"›",85,366,55,38,()=>{values[key]=field.text;Conflict(host,keys,options,values,index+1,done);}).interactable=index+1<keys.Count;
        ActionButton(p,ApplyLabel,p.rect.width-150,366,128,38,()=>{values[key]=field.text;done();},true);
    }
    internal static void ReviewLegacy(RectTransform host,Dictionary<string,string> incoming,Action saved)
    {
        var group=Loc.SelectedLanguageGroup;
        string key=Language;
        var options=new Dictionary<string,List<(string File,string Value)>>();
        var values=new Dictionary<string,string>();
        foreach(var item in incoming)
        {
            string lookup=item.Key;
            if(lookup.StartsWith("@mod(")&&lookup.Contains(") "))lookup=lookup.Substring(lookup.IndexOf(") ",StringComparison.Ordinal)+2);
            string? old=null;
            if(group?.Entries.TryGetValue(item.Key,out old)!=true)group?.Entries.TryGetValue(lookup,out old);
            if(old==item.Value)continue;
            if(!string.IsNullOrWhiteSpace(old))
            {
                options[item.Key]=new(){(key,old!), (T("Legacy","旧资料","舊資料"),item.Value)};
                values[item.Key]=old!;
            }
            else values[item.Key]=item.Value;
        }
        void Draw()
        {
            var p=Dialog(host,T("Import legacy translations","迁移旧译名与简介","遷移舊譯名與簡介"),245);
            Plate(p,"LanguageSummary",15,64,p.rect.width-30,38,ModConfigLook.Surface(new Color(.13f,.21f,.29f)),5);
            Caption(p,(group?.DisplayOrStem??key)+"    ·    "+T("New entries","新增","新增")+" "+(values.Count-options.Count),65);
            if(options.Count>0)ActionButton(p,T("Conflicting entries","冲突","衝突")+" "+options.Count+"  ›",22,110,p.rect.width-44,38,
                ()=>Conflict(host,options.Keys.ToList(),options,values,0,Draw));
            ActionButton(p,Cancel,p.rect.width-240,183,95,38,Close);
            ActionButton(p,ApplyLabel,p.rect.width-135,183,113,38,()=>{
                if(Language!=key)throw new IOException(key);
                if(!Loc.WriteTranslations(values,out var error))throw new IOException(error);
                Close();saved();
            },true).interactable=values.Count>0;
        }
        Draw();
    }
}
// Avoid missing-glyph squares on TMP fonts that lack the triangle code points.
internal sealed class TranslationArrow:MaskableGraphic
{
    internal static RectTransform Draw(RectTransform parent,bool center,float width)
    {
        var r=OverviewUi.Rect("TranslationArrow",parent);
        r.anchorMin=r.anchorMax=new Vector2(center?.5f:1f,.5f);
        r.pivot=new Vector2(.5f,.5f);
        r.anchoredPosition=new Vector2(center?0:-13,0);
        r.sizeDelta=new Vector2(width,width*.58f);
        var triangle=r.gameObject.AddComponent<TranslationArrow>();
        TranslationToolbarPalette.Apply(triangle,TranslationToolbarPalette.Part.Arrow);
        triangle.raycastTarget=false;
        return r;
    }
    public override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        var r=rectTransform.rect;
        mesh.AddVert(new Vector3(r.xMin,r.yMax),color,Vector2.zero);
        mesh.AddVert(new Vector3(r.xMax,r.yMax),color,Vector2.zero);
        mesh.AddVert(new Vector3(r.center.x,r.yMin),color,Vector2.zero);
        mesh.AddTriangle(0,1,2);
    }
}
internal sealed class TranslationFocus:MonoBehaviour
{
    internal RectTransform? Anchor;
    private void OnDisable()
    {
        if(Anchor!=null && Anchor.gameObject.activeInHierarchy && EventSystem.current!=null)
            EventSystem.current.SetSelectedGameObject(Anchor.gameObject);
    }
}
internal sealed class TranslationCaptions:MonoBehaviour
{
    internal Action? Refresh;
    private int revision=-1;
    private void Update(){if(revision!=Loc.TranslationRevision){revision=Loc.TranslationRevision;Refresh?.Invoke();}}
}
