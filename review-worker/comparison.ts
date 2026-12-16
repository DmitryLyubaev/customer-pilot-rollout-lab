export type Allocation = { id:string; cents:number };
export type Schedule = { schedule:string; revision:string; lines:Allocation[] };

export function compareSchedules(old: Schedule, current: Schedule) {
  const before = new Map(old.lines.map(line=>[line.id,line.cents]));
  const after = new Map(current.lines.map(line=>[line.id,line.cents]));
  const rollup = (lines: Allocation[]) => lines.reduce((sum,line)=>sum+line.cents,0);
  const rows = [...new Set([...before.keys(),...after.keys()])].sort().map(id=>({
    id,before:before.get(id) ?? null,after:after.get(id) ?? null,
  })).filter(row=>row.before!==row.after);
  return { beforeRevision:old.revision,afterRevision:current.revision,beforeTotal:rollup(old.lines),
    afterTotal:rollup(current.lines),rows };
}

export type ScheduleComparison = ReturnType<typeof compareSchedules>;
