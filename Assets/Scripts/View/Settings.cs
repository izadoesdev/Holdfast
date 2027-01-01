using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Siltline
{
    public sealed partial class FieldHud
    {
        // Keyboard order follows the visible rows, including the monitor's own modes.
        readonly List<(Action action,int first,int index,int count)> settingsKeys=new(13);
        int settingsFocus=-1;
        int keyGroup,binding=-1,keyConflict=-1;
        string keyError;
        internal bool EditingKeys { get; private set; }
        bool BindingPrompt => binding>=0;
        internal bool SettingSelected => EditingKeys || settingsFocus>=0;

        internal void CloseKeys()
        {
            EditingKeys=false;
            keyGroup=0;
            settingsFocus=-1;
            SetBindingPrompt();
        }

        void SetBindingPrompt(int index=-1,int conflict=-1)
        {
            binding=index;
            keyConflict=conflict;
            keyError=null;
            // Discard the previous pane's targets until the new controls are drawn.
            drawnAt=default;
        }

        internal bool BackFromKeys()
        {
            if (!EditingKeys) return false;
            play.Act(BindingPrompt?Action.CancelKey:Action.EditKeys);
            return true;
        }

        internal bool EditBinding(Action action,int id)
        {
            var prefs=play.Prefs;
            if (play.Menu!=Panel.Options || prefs.Rows!=prefs.Controls || !LayoutCurrent) return false;
            var keys=prefs.Keys;
            switch (action)
            {
                case Action.EditKeys:
                    EditingKeys=!EditingKeys;
                    keyGroup=0;
                    if (settingsFocus>=0) settingsFocus=0;
                    break;
                case Action.KeyGroup when EditingKeys && !BindingPrompt && (uint)id<keys.GroupCount:
                    keyGroup=id;
                    if (settingsFocus>=0) settingsFocus=0;
                    break;
                case Action.BindKey when EditingKeys && !BindingPrompt && (uint)id<keys.Count && keys.Group(id)==keyGroup:
                    SetBindingPrompt(id);
                    return true;
                case Action.SwapKeys when keyConflict>=0:
                    keys.Swap(binding,keyConflict);
                    break;
                case Action.CancelKey when BindingPrompt:
                    break;
                case Action.ResetKeys when EditingKeys && !BindingPrompt:
                    keys.Defaults();
                    break;
                default: return false;
            }
            SetBindingPrompt();
            return true;
        }

        internal bool ReadBinding(Keyboard keyboard)
        {
            if (!BindingPrompt) return false;
            if (!LayoutCurrent) return true;
            if (keyboard.escapeKey.wasPressedThisFrame) play.Act(Action.CancelKey);
            else if (keyConflict>=0)
            {
                if (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame)
                    play.Act(Action.SwapKeys);
            }
            else if (play.Prefs.Keys.Capture(keyboard,binding,out int conflict,out string error))
            {
                if (error!=null) keyError=error;
                else if (conflict>=0) SetBindingPrompt(binding,conflict);
                else { SetBindingPrompt(); play.BoundKey(); }
            }
            return true;
        }

        internal void NavigateSettings(int vertical,int horizontal,bool enter)
        {
            int count=settingsKeys.Count;
            if (!LayoutCurrent || count==0) return;
            if (vertical!=0)
            {
                if (settingsFocus<0 && vertical<0) settingsFocus=0;
                settingsFocus=(settingsFocus+vertical+count)%count;
                return;
            }
            if (EditingKeys && horizontal!=0)
            {
                int groups=play.Prefs.Keys.GroupCount;
                play.Act(Action.KeyGroup,(keyGroup+horizontal+groups)%groups);
                return;
            }
            if ((uint)settingsFocus>=count) return;
            var (action,first,index,n)=settingsKeys[settingsFocus];
            if (n==1) { if (enter) play.Act(action,first); return; }
            // Enter turns a switch over.
            if (enter && n==2) horizontal=1;
            if (horizontal==0) return;
            int next=index<0?(horizontal>0?0:n-1):(index+horizontal+n)%n;
            play.Act(action,action is Action.CycleResolution or Action.CycleRefresh?horizontal:first+next);
        }

        // Settings and the field guide are one book: its topics on the left, the open one beside them. It grows only with the letters.
        const float BookWidth=744, BookHeight=580, BookList=216;
        (Rect list,Rect page) Book()
        {
            float width=Mathf.Min(BookWidth*Mathf.Max(1,SetupScale),w-2*Edge);
            var book=new Rect(w-Edge-width,h-Edge-BookHeight,width,BookHeight);
            PanelPlate(book,desk);
            Block(book.x+BookList,book.y,Hairline,book.height,fieldRule);
            return (new Rect(book.x+Gap,book.y+Gap,BookList-2*Gap,book.height-2*Gap),
                new Rect(book.x+BookList+DeskPad,book.y+DeskPad,book.width-BookList-2*DeskPad,book.height-2*DeskPad));
        }

        // One line of a list, one of them open.
        void Topic(Rect line,string name,bool on,Action action,int id)
        {
            bool hot=action!=Action.Block && Hitbox(line,action,id:id);
            if (on || hot) Paint(line,Fade(friendlyMark,on?.11f:.06f));
            if (on) Block(line.x,line.y,2,line.height,friendlyMark);
            Text(name,line.x+DeskPad-Gap,line.center.y,Letters.Body,on || hot?white:paper,on?Type.Heavy:Type.Book,max:line.width-DeskPad);
        }

        // Under the rows stand the help for one of them and what is done to the whole page.
        const float BookFoot=108;
        // Settings help may take two lines of larger letters. The key lists need their height and have one line of help.
        float SettingsFoot => Mathf.Max(BookFoot,2*ParagraphPitch(Letters.Body)+ControlHeight+14);
        void SettingsPage()
        {
            var prefs=play.Prefs;
            CampBackdrop();
            PageTitle(EditingKeys?"Change keys":"Settings");
            var (list,page)=Book();
            int topics=EditingKeys?prefs.Keys.GroupCount:prefs.Pages.Length;
            for (int i=0;i<topics;i++)
                Topic(new Rect(list.x,list.y+i*ControlHeight,list.width,ControlHeight),
                    EditingKeys?prefs.Keys.GroupName(i):prefs.Pages[i].name,i==(EditingKeys?keyGroup:prefs.Page),
                    BindingPrompt?Action.Block:EditingKeys?Action.KeyGroup:Action.SettingsPage,i);
            settingsKeys.Clear();
            if (BindingPrompt) { KeyPrompt(page); return; }

            string help=EditingKeys?KeyRows(page):SettingRows(page);
            float right=page.xMax;
            float deep=EditingKeys?BookFoot:SettingsFoot;
            var foot=new Rect(page.x,page.yMax-deep,page.width,deep);
            Block(page.x-DeskPad,foot.y,page.width+2*DeskPad,Hairline,fieldRule);
            if (EditingKeys) Extra("Reset keys",Action.ResetKeys,"Puts all keys back as they were.");
            else
            {
                Extra("Reset page",Action.Defaults,prefs.Page==prefs.DiagnosticsPage?
                    "Puts everything back as it was. Your choice for diagnostics stays.":"Puts this page back as it was.");
                if (prefs.Rows==prefs.Controls) Extra("Change keys",Action.EditKeys,"Every key used in battle.");
                if (prefs.Rows==prefs.Audio)
                {
                    Extra("Play sample",prefs.CanPlaySample?Action.PlaySample:Action.Block,"Plays the sound of selecting a unit.");
                    if (!prefs.CanPlaySample)
                        help=prefs.Mute.Enabled?"All sounds are muted.":!prefs.Volume.Enabled?"Master volume is at 0%.":Join(prefs.Selection.Name," is at 0%.");
                }
            }
            Paragraph(help,foot.x,foot.y+10,foot.width,Letters.Body,muted);

            void Extra(string label,Action action,string explain,string key=null)
            {
                float width=Length(label,Letters.Body,Type.Heavy)+36;
                var button=new Rect(right-width,foot.yMax-ControlHeight,width,ControlHeight);
                right=button.x-Gap;
                bool selected=action!=Action.Block && settingsKeys.Count==settingsFocus;
                if (action!=Action.Block) settingsKeys.Add((action,0,0,1));
                if (selected || settingsFocus<0 && button.Contains(mouse)) help=explain;
                Button(button,label,action,selected,key:selected?"Enter":key);
            }
        }

        // Every value is a place on a line, on and off is a switch. Returns what the row at hand is for.
        string SettingRows(Rect page)
        {
            float wide=Mathf.Max(1,SetupScale),name=196*wide,value=108*wide;
            var prefs=play.Prefs;
            var rows=prefs.Rows;
            float y=page.y-DeskPad+Gap;
            // The longest page closes up its rows where larger help takes a deeper foot.
            float step=Mathf.Min(ControlHeight,(page.yMax-SettingsFoot-y)/rows.Length);
            string help=null;
            for (int row=rows==prefs.Graphics?-1:0;row<rows.Length;row++)
            {
                var item=row<0?null:rows[row];
                var labels=item?.Labels ?? Preferences.PresetNames;
                if (labels.Length<2 || item==prefs.Refresh && prefs.Window.Value!=2) continue;
                bool fog=item==prefs.FogOfWar && play.AgainstPlayers;
                bool off=item?.Needs is { Enabled:false };
                int active=item?.Selected ?? prefs.CurrentPreset,first=row<0?0:row*10;
                var action=row<0?Action.Preset:item==prefs.Size?Action.CycleResolution:item==prefs.Refresh?Action.CycleRefresh:Action.SetPreference;
                var line=new Rect(page.x,y,page.width,step);
                var area=new Rect(page.x-DeskPad+Gap,y,page.width+2*(DeskPad-Gap),step);
                y+=step;
                bool focus=settingsFocus<0 ? area.Contains(mouse) : !off && settingsFocus==settingsKeys.Count;
                if (!off) settingsKeys.Add((action,first,active,labels.Length));
                if (focus)
                {
                    Paint(area,Fade(friendlyMark,.07f));
                    if (settingsFocus>=0) Block(area.x,area.y,2,area.height,friendlyMark);
                }
                if (focus || help==null) help=fog?"Fog stays on when playing against other people.":off?$"Turn on {item.Needs.Name.ToLowerInvariant()} to use this.":
                    item?.Help ?? "Pick a level, then change what you like.";
                string title=fog?"Solo and co-op fog":item?.Name ?? "Preset";
                if (labels.Length==2 && labels[0]=="Off")
                {
                    Text(title,line.x,line.center.y,Letters.Body,muted);
                    Switch(line,active==1,action,first+1-active);
                }
                else if (action is Action.CycleResolution or Action.CycleRefresh)
                {
                    StepRow(line,title,labels[active],0,0,Action.Block,name:name,room:value);
                    float from=line.x+name+Gap-11,to=line.xMax-value-Gap+11;
                    Turn(new Rect(from,line.y+4,32,32),-1);
                    Turn(new Rect(to-32,line.y+4,32,32),1);
                    float track=from+40,length=to-40-track;
                    Block(track,line.center.y-1.5f,length,3,Fade(white,.24f));
                    Block(track,line.center.y-1.5f,length*active/(labels.Length-1),3,friendlyMark);
                }
                else
                {
                    float clear=opacity;
                    if (off) opacity*=.45f;
                    StepRow(line,title,active<0?"Custom":labels[active],labels.Length,active,off?Action.Block:action,first:first,name:name,room:value);
                    opacity=clear;
                }

                void Turn(Rect box,int step)
                {
                    if (Hitbox(box,action,id:step)) Paint(box,raised);
                    Sign("back",box.center,Signs.Middle,white,step>0);
                }
            }
            if (prefs.Page==prefs.DiagnosticsPage)
                Paragraph(MatchSharing.Allowed ? "After each battle, Share sends Databuddy its result and length, map, mode, difficulty, solo or network play, the game version and system, how smoothly the game ran, its memory use, and counts of faults such as failed orders, stalls and lost connections, and of quiet towns and radio calls. No names, IDs, logs or saved battles. As with any website, Databuddy sees your internet address. Local keeps logs here for 14 days and sends nothing." :
                    "Your browser's privacy settings block sharing. Local keeps logs here for 14 days.",page.x,y+Gap,page.width,Letters.Body,paper);
            return help;
        }

        string KeyRows(Rect page)
        {
            var keys=play.Prefs.Keys;
            float y=page.y-DeskPad+Gap;
            int rows=0;
            for (int i=0;i<keys.Count;i++) if (keys.Group(i)==keyGroup) ++rows;
            float step=Mathf.Min(ControlHeight,(page.yMax-BookFoot-y)/rows);
            for (int i=0;i<keys.Count;i++)
            {
                if (keys.Group(i)!=keyGroup) continue;
                var line=new Rect(page.x-DeskPad+Gap,y,page.width+2*(DeskPad-Gap),step);
                y+=line.height;
                bool hot=Hitbox(line,Action.BindKey,id:i),focus=settingsKeys.Count==settingsFocus;
                settingsKeys.Add((Action.BindKey,i,0,1));
                if (hot || focus) Paint(line,Fade(friendlyMark,focus?.11f:.07f));
                if (focus) Block(line.x,line.y,2,line.height,friendlyMark);
                Text(keys.Name(i),page.x,line.center.y,Letters.Body,hot || focus?white:paper);
                AssignedKey(keys.Label(i),page.xMax,line.center.y);
            }
            Debug.Assert(settingsKeys.Count>0 && step>=Tall(Letters.Body)*1.5f,"Check key group layout");
            return "Click an action or select it with Enter, then press a new key.";
        }

        void AssignedKey(string key,float right,float cy)
        {
            if (key==null) Text("None",right,cy,Letters.Body,muted,align:Align.Right);
            else KeyLabel(key,right,cy);
        }

        void KeyPrompt(Rect page)
        {
            var keys=play.Prefs.Keys;
            bool swap=keyConflict>=0;
            float y=page.y+66,now=swap?page.xMax-150:page.xMax;
            Text(swap?"This key is already in use":"Press a new key",page.x,page.y+14,Letters.Head,white,Type.Heavy);
            Text("Now",now,y,Letters.Body,muted,align:Align.Right);
            if (swap) Text("After",page.xMax,y,Letters.Body,muted,align:Align.Right);
            void Pairing(int index,int other)
            {
                y+=ControlHeight;
                Text(keys.Name(index),page.x,y,Letters.Body,white,Type.Heavy,max:now-page.x-KeySpace(keys.Label(index))-Gap);
                AssignedKey(keys.Label(index),now,y);
                if (swap) AssignedKey(keys.Label(other),page.xMax,y);
            }
            Pairing(binding,keyConflict);
            if (swap) Pairing(keyConflict,binding);
            if (keyError!=null) Paragraph(keyError,page.x,y+ControlHeight,page.width,Letters.Body,white);
            else if (!swap && keys.Optional(binding)) Paragraph("Delete leaves this without a key.",page.x,y+ControlHeight,page.width,Letters.Body,muted);
            float half=(page.width-Gap)*.5f;
            Button(new Rect(page.x,page.yMax-PlayHeight,swap?half:page.width,PlayHeight),"Cancel",Action.CancelKey,key:"Esc");
            if (swap) Button(new Rect(page.xMax-half,page.yMax-PlayHeight,half,PlayHeight),"Swap keys",Action.SwapKeys,true,key:"Enter");
        }
    }
}
