// Headless adapter for the unmodified upstream Raidboss engine. No browser, DOM,
// ACT, sockets, or CLR host bindings. All data crosses the boundary as JSON.
import { PopupText, PopupTextGenerator } from 'upstream/ui/raidboss/popup-text';
import { TimelineUI, TimelineController, TimelineLoader } from 'upstream/ui/raidboss/timeline';
import options from 'upstream/ui/raidboss/raidboss_options';
import Util from 'upstream/resources/util';
import { setOverlayHandlerOverride } from 'upstream/resources/overlay_plugin_api';
import files from 'fantasia-zone-files';

let notices: any[] = [], errors: string[] = [], combatants: any[] = [];
let generation = 0, timerId = 0, now = 0, currentAction = "";
let timers = new Map<number, {due:number, fn:()=>void}>();
function timer(fn:()=>void, ms:number) {
  if (timers.size >= 512) throw Error('timer limit');
  timers.set(++timerId,{due:now+Math.max(0,Number(ms)||0),fn});
  return timerId;
}
const g:any = globalThis;
g.window = { location:{search:''}, OverlayPluginApi:{ready:true,callHandler:(raw:string,cb?:Function)=>{
  const request=JSON.parse(raw);
  if(request.call==='subscribe') cb?.('{}');
  else cb?.('{"$error":true}');
}}, setTimeout:timer, clearTimeout:(id:number)=>timers.delete(id) };
g.document = {getElementById:()=>null};
g.setTimeout=timer; g.clearTimeout=g.window.clearTimeout;
// Never export a host object or callback. Unknown bridge operations fail closed.
g.console = {log:()=>{},warn:()=>{},assert:(ok:boolean)=>{if(!ok)errors.push('assertion')},error:(...xs:any[])=>{if(errors.length<20)errors.push(String(xs[0]).slice(0,300))}};
setOverlayHandlerOverride('getCombatants', ((req:any)=>Promise.resolve({combatants:combatants.filter(c=>
  (!req.ids || req.ids.includes(c.ID))&&(!req.names||req.names.includes(c.Name))).map(c=>({...c}))})) as any);

class NativePopup extends PopupText {
  override HookOverlays() {} // direct event bridge, not an external overlay
  override AddDebugInstructions() {}
  override _createTextFor(helper:any,text:string,severity:any,_key:any,duration:number) {
    if(!text || notices.length>=64)return;
    notices.push({id:helper.trigger?.id??'',action:currentAction||'',text:text.slice(0,500),severity,duration:Math.min(30,Math.max(0.5,duration||3)),countdown:helper.countdown??0,generation});
  }
  override _playAudioFile() {} // native HUD owns sound
  party(p:any) {this.partyTracker.onPartyChanged({type:'PartyChanged',party:p});}
}
class NativeTimeline extends TimelineUI {
  popup?:PopupTextGenerator;
  override SetPopupTextInterface(p:PopupTextGenerator){this.popup=p;}
  override OnShowInfoText(t:string,time:number){this.popup?.Info(t,time);}
  override OnShowAlertText(t:string,time:number){this.popup?.Alert(t,time);}
  override OnShowAlarmText(t:string,time:number){this.popup?.Alarm(t,time);}
  override OnTrigger(t:any,m:any,time:number){this.popup?.Trigger(t,m,time);}
}
let popup:NativePopup, timeline:TimelineController;
function reset() {
  generation++;timers.clear();notices=[];errors=[];combatants=[];
  if(popup){popup.SetInCombat(false);popup.Reset();}timers.clear();
}
// Input uses the upstream raw network-log format. No fake fields are injected by JS.
g.fantasiaInit = (zone:number,name:string,player:string,job:number,party:string) => {
  reset();
  const opts:any={...options, ParserLanguage:'en',DisplayLanguage:'ja',AlertsLanguage:'ja',TimelineLanguage:'ja',AudioAllowed:false,SoundAlertsEnabled:false,SpokenAlertsEnabled:false,GroupSpokenAlertsEnabled:false,RumbleEnabled:false};
  const ui=new NativeTimeline();
  timeline=new TimelineController(opts,ui,files);
  popup=new NativePopup(opts,new TimelineLoader(timeline),files);
  timeline.SetPopupTextInterface(new PopupTextGenerator(popup));
  popup.party(JSON.parse(party));
  popup.OnPlayerChange({detail:{name:player,job:Util.jobEnumToJob(job),currentHP:1}} as any);
  popup.OnChangeZone({type:'ChangeZone',zoneID:zone,zoneName:name});
  return 'ready';
};
g.fantasiaParty = (party:string)=>popup.party(JSON.parse(party));
g.fantasiaReset = ()=>reset();
g.fantasiaCombat = (combat:boolean)=>{
  popup.SetInCombat(combat);
  if(!combat){timers.clear();notices=[];timeline.SetInCombat(false);return;}
  // Actual game combat-entry transition is the standard upstream timeline sync.
  // There is no ACT process: ACT-related fields are explicitly false.
  const raw=`260|${new Date().toISOString()}|0|1|0|1|`;
  timeline.OnNetLog({type:'LogLine',rawLine:raw,line:raw.split('|')});
};
g.fantasiaSnapshot = (json:string)=>{combatants=JSON.parse(json);};
g.fantasiaLog = (raw:string)=>{const line=raw.split('|');currentAction=(line[0]==='20'||line[0]==='21'||line[0]==='22')?line[4]??'':'';const e:any={type:'LogLine',rawLine:raw,line};try{popup.OnNetLog(e);timeline.OnNetLog(e);}finally{currentAction='';}};
g.fantasiaTick = (ms:number)=>{
  now=ms;
  const due=[...timers.entries()].filter(([,t])=>t.due<=now).sort((a,b)=>a[1].due-b[1].due).slice(0,128);
  for(const [id,t] of due){if(timers.delete(id))t.fn();}
};
g.fantasiaDrain = ()=>{const result=JSON.stringify({notices,errors});notices=[];errors=[];return result;};
