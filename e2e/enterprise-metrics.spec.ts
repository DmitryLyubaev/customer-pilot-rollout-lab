import { expect, test } from "@playwright/test";
import { mkdir, writeFile } from "node:fs/promises";
import { join } from "node:path";
import { LabServer } from "./backend";
import { unitApi } from "./enterprise-fixture";

test("Prometheus and the provisioned Grafana source return observed Harbour health",async({page})=>{
  test.skip(process.env.ENTERPRISE_METRICS_TEST!=="1","Start the local operations profile");
  test.setTimeout(35_000);
  const lab=new LabServer();
  const prometheus="http://127.0.0.1:19090";
  const grafana="http://127.0.0.1:13030";
  const evidence=process.env.ENTERPRISE_OPS_EVIDENCE_DIR;
  const started=Date.now()/1000;
  try{
    await lab.start(undefined,{PILOT_ENTERPRISE:"1",PILOT_METRICS_PORT:"19090",OTEL_METRIC_EXPORT_INTERVAL:"1000"});
    const api=unitApi(page.request,lab);
    expect((await api.post("import",{},"preparer")).ok()).toBeTruthy();
    const dashboard=await page.request.get(grafana+"/api/dashboards/uid/kestrel-operations");
    expect(dashboard.ok(),await dashboard.text()).toBeTruthy();
    const config=await dashboard.json();
    expect(config.dashboard.panels[0].targets[0].expr).toBe("pilot_backlog");
    const expression='pilot_backlog{unit="harbour"}';
    type Sample = {metric:Record<string,string>;value:[number,string]};
    async function read(origin:string, query:string):Promise<Sample[]> {
      const response=await page.request.get(origin+"/api/v1/query?query="+encodeURIComponent(query));
      if(!response.ok()) return [];
      return (await response.json()).data.result;
    }
    async function current(origin:string){
      const timestamps=await read(origin,"timestamp("+expression+")");
      const fresh=new Set(timestamps.filter(row=>Number(row.value[1])>=started).map(row=>row.metric.instance));
      return (await read(origin,expression)).filter(row=>fresh.has(row.metric.instance));
    }
    const proxy=grafana+"/api/datasources/proxy/uid/pilot-prometheus";
    await expect.poll(async()=>Number((await current(prometheus))[0]?.value[1]),{timeout:14000}).toBe(10);
    await expect.poll(async()=>Number((await current(proxy))[0]?.value[1]),{timeout:6000}).toBe(10);
    if(evidence){
      await mkdir(evidence,{recursive:true});
      const values=(await current(prometheus)).map((sample:{metric:Record<string,string>;value:[number,string]})=>({
        metric:sample.metric,value:Number(sample.value[1]),
      }));
      expect(values).toHaveLength(1);
      expect(Object.keys(values[0]!.metric).every(key=>["__name__","job","unit","instance"].includes(key))).toBeTruthy();
      await writeFile(join(evidence,"grafana-prometheus.json"),JSON.stringify({expression,expected:10,
        prometheus:values,grafana:config.dashboard.uid,grafanaValue:Number((await current(proxy))[0]?.value[1])},null,2)+"\n");
      await page.goto(grafana+"/d/kestrel-operations/kestrel-operations");
      await expect(page.getByText("Pending cases",{exact:true})).toBeVisible();
      await expect(page.getByText("harbour",{exact:true}).first()).toBeVisible({timeout:10000});
      await page.screenshot({path:join(evidence,"grafana.png")});
    }
  }finally{await lab.stop();}
});
