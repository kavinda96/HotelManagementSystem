import { ui } from "./language";
import {useState} from "react";
import {createPortal} from "react-dom";
import {Drawer} from "./Controls";

type Item={id:string;kind:string;title:string;description:string;count:number;url:string};
type Feed={scope:string;items:Item[];history?:string;unavailable:boolean};
type Marks=Record<string,"Done"|"Dismissed">;
const paths:Record<string,string>={
  bell:"M5 10a7 7 0 0 1 14 0v4l2 3H3l2-3z M10 20q2 3 4 0",
  pending:"M5 4h14v16H5z M9 12l2 2 4-5",
  late:"M12 3a9 9 0 1 0 .01 0 M12 7v5l3 2",
  failed:"M12 3 2 20h20z M12 9v5 M12 16v1",
  mail:"M3 5h18v14H3z M3 6l9 7 9-7",
  check:"M4 12l5 5L20 6"
};
function Glyph({kind}:{kind:string}){
  return <svg aria-hidden="true" viewBox="0 0 24 24" width="21" height="21" fill="none" stroke="currentColor" strokeWidth="1.8" strokeLinecap="round" strokeLinejoin="round"><path d={paths[kind]??paths.mail}/></svg>
}
function readFeed():Feed|null {
  const data=document.querySelector<HTMLElement>("[data-orchid-shell]")?.dataset.notifications;
  try{return data?JSON.parse(data):null;}catch{return null;}
}
export function Notifications(){
  const [feed]=useState(readFeed);
  const [open,setOpen]=useState(false);
  const [filter, setFilter] = useState("");
  const [archive,setArchive]=useState(false);
  const key="keeper.alerts."+feed?.scope;
  const [marks,setMarks]=useState<Marks>(()=>{
    try{return JSON.parse(localStorage.getItem(key)??"{}")??{};}catch{return {};}
  });
  if(!feed)return null;
  const guest=(x:Item)=>x.kind==="arrival"||x.kind==="checkout";
  const archived=(x:Item)=>!!marks[x.id];
  const active=feed.items.filter(x=>!archived(x));
  const saved=feed.items.filter(archived);
  const count=active.reduce((sum,x)=>sum+x.count,0);
  const query = filter.trim().toLowerCase();
  const visible = (archive?saved:active).filter(x => (ui(x.title)+" "+ui(x.description)+" "+x.title+" "+x.description).toLowerCase().includes(query));
  function mark(id:string,value?:"Done"|"Dismissed"){
    const next:Marks={};
    for(const item of saved)next[item.id]=marks[item.id]!;
    if(value)next[id]=value;else delete next[id];
    setMarks(next);
    try{localStorage.setItem(key,JSON.stringify(next));}catch{/* Session-only when storage is blocked. */}
  }
  return <>
    <button type="button" aria-label={ui("Notifications")} title={ui("Notifications")} aria-haspopup="dialog" aria-expanded={open}
      className="nc-bell" onClick={()=>{setFilter("");setArchive(false);setOpen(true)}}>
      <Glyph kind="bell"/>{count>0&&<b>{count>99?"99+":count}</b>}
    </button>
    {open&&createPortal(<Drawer title={ui("Notifications")} close={()=>setOpen(false)}>
      <div className="nc">
        <div className="nc-tabs">
          <button type="button" aria-pressed={!archive} onClick={()=>setArchive(false)}>{ui("Pending")} · {count}</button>
          <button type="button" aria-pressed={archive} onClick={()=>setArchive(true)}>{ui("Cleared")} · {saved.reduce((sum,x)=>sum+x.count,0)}</button>
        </div>
        <input type="search" className="nc-filter" aria-label={ui("Filter notifications")} placeholder={ui("Filter notifications")} autoComplete="off"
          value={filter} onChange={e=>setFilter(e.target.value)}/>
        {query && !visible.length && <p role="status">{ui("No matching notifications in this list.")}</p>}
        {feed.unavailable&&<p role="alert">Some updates are unavailable. Refresh before sending a message.</p>}
        {visible.some(x=>!guest(x))&&<nav aria-label={ui(archive?"Cleared alerts":"Needs attention")}>
          <h3>{ui(archive?"Cleared alerts":"Needs attention")}</h3>
          {visible.filter(x=>!guest(x)).map(x=><div key={x.id}><a className="nc-row" data-queue={x.kind} href={x.url}>
            <i><Glyph kind={x.kind}/></i><span><strong>{ui(x.title)}</strong><small>{ui(x.description)}</small></span><b>{x.count}</b>
          </a>
          {<div className="nc-actions">
            <button type="button" onClick={()=>mark(x.id,archive?undefined:"Dismissed")}>{ui(archive?"Restore":"Clear")}</button>
            <small>Only on this browser. The task stays open.</small>
          </div>}</div>)}
        </nav>}
        {visible.some(guest)&&<section>
          <h3>{ui("Guest messages")}</h3>
          {visible.filter(guest).map(x=><div key={x.id} className="nc-entry">
            <a className="nc-row" href={x.url}><i><Glyph kind="mail"/></i><span><strong>{ui(x.title)}</strong><small>{ui(x.description)}</small></span>→</a>
            <div className="nc-actions">{archive?<><small>{ui(marks[x.id] || "")}</small><button onClick={()=>mark(x.id)}>{ui("Restore")}</button></>:
              <><button onClick={()=>mark(x.id,"Done")}>{ui("Mark as done")}</button><button onClick={()=>mark(x.id,"Dismissed")}>{ui("Dismiss")}</button></>}
            </div>
          </div>)}
          <small>Clearing a reminder only changes your list in this browser.</small>
        </section>}
        {!(archive?saved:active).length&&!feed.unavailable&&<div className="nc-empty" role="status"><Glyph kind="check"/>
          <strong>{ui(archive?"No cleared reminders":"You’re all caught up")}</strong></div>}
        {feed.history&&<a className="nc-history" href={feed.history}>Email delivery history →</a>}
      </div>
    </Drawer>,document.body)}
  </>;
}
