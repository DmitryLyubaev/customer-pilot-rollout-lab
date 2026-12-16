import { expect,it } from "vitest";
import { explain } from "./explanation";

it("cites reviewed revisions and names the retained approval",()=>{
  const row={id:"WL-042",
    documents:[{schedule:"B",revision:"B2",lines:[]},{schedule:"F",revision:"F1",lines:[]}],
    tasks:[{id:"cash",label:"Cash review",state:"Reopened",dependencies:["B"]},
      {id:"fees",label:"Fee review",state:"Approved",dependencies:["F"]}],
    comparison:{beforeRevision:"B1",afterRevision:"B2",beforeTotal:20000,afterTotal:20000,rows:[{id:"L01",before:12000,after:10000}]},
  };
  const output=explain(row);
  expect(output.draft).toContain("L01");
  expect(output.draft).toContain("Fee review");
  expect(output.references).toEqual(["B1","B2","F1"]);
  expect(output.rulesOnly).toBe("1 reopened. 1 approved. 0 dependency gaps.");
  expect(output.simulated).toBe(true);
  const missing=explain({...row,documents:row.documents.slice(0,1)});
  expect(missing.certainty).toBe("Unknown");
  expect(missing.draft).toContain("manual review");
});
