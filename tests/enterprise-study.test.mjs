import { test } from "node:test";
import assert from "node:assert/strict";
import { summarizeStudy } from "../scripts/enterprise-study.ts";

test("a matched task keeps correctness, effort, rework and the adverse result",()=>{
  const plain={task:"Recovery",variant:"unassisted",correct:true,steps:3,rework:0,elapsedMs:500};
  const assisted={...plain,variant:"assisted",correct:false,steps:4,rework:1,elapsedMs:620};
  const [pair]=summarizeStudy([plain,assisted]);
  assert.deepEqual(pair,{
    task:"Recovery",unassisted:plain,assisted,deltas:{steps:1,rework:1,elapsedMs:120},adverse:["Correctness","Steps","Rework","Time"],
  });
  assert.throws(()=>summarizeStudy([plain]),/two matched variants/);
});
