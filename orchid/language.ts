// Translate known UI labels only. Never pass guest or hotel data here.
const resource = document.getElementById("keeper-si");
const labels:Record<string,string> = resource ? JSON.parse(resource.textContent || "{}") : {};
export function ui(key:string):string {
  return Object.prototype.hasOwnProperty.call(labels,key) ? labels[key]! : key;
}
export const sinhala = !!resource;
