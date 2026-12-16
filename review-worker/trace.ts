const hex = (size: number) => Array.from(crypto.getRandomValues(new Uint8Array(size)),
  byte=>byte.toString(16).padStart(2,"0")).join("");

export function traceFor(incoming?:string) {
  const parent=/^00-([a-f0-9]{32})-([a-f0-9]{16})-([a-f0-9]{2})$/.exec(incoming ?? "");
  const traceId=parent?.[1] ?? hex(16);
  const spanId=hex(8);
  const parentSpanId=parent?.[2];
  return { traceId,spanId,parentSpanId,header:`00-${traceId}-${spanId}-01`,
    startTimeUnixNano:(BigInt(Date.now())*1_000_000n).toString() };
}

export async function traceWorker(origin: string, trace: ReturnType<typeof traceFor>, route:string,status:number) {
  if (origin !== "http://127.0.0.1:14318") return;
  const attrs=(key:string,value:string)=>({key,value:{stringValue:value}});
  const span={
    traceId:trace.traceId,spanId:trace.spanId,parentSpanId:trace.parentSpanId,
    name:"engagement.worker",kind:2,startTimeUnixNano:trace.startTimeUnixNano,
    endTimeUnixNano:(BigInt(Date.now())*1_000_000n).toString(),
    status:{code:status>=400?2:1},
    attributes:[attrs("review.route",route),attrs("review.response_status",String(status))],
  };
  try {
    await fetch(origin+"/v1/traces",{method:"POST",headers:{"content-type":"application/json"},
      body:JSON.stringify({resourceSpans:[{
        resource:{attributes:[attrs("service.name","engagement-review-worker")]},
        scopeSpans:[{scope:{name:"engagement-review-worker"},spans:[span]}],
      }]}),signal:AbortSignal.timeout(1500)});
  } catch { /* Trace export is independent of local review decisions. */ }
}
