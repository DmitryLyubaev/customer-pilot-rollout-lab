import { expect,it } from "vitest";
import { compareSchedules } from "./comparison";

it("identifies both changed allocations despite equal totals",()=>{
  const before={schedule:"B",revision:"B1",lines:[{id:"L01",cents:12000},{id:"L02",cents:8000}]};
  const same=compareSchedules(before,{...before,revision:"B2",lines:[...before.lines].reverse()});
  expect(same.rows).toEqual([]);
  const changed=compareSchedules(before,{...before,revision:"B2",lines:[{id:"L02",cents:10000},{id:"L01",cents:10000}]});
  expect(changed.beforeTotal).toBe(20000);
  expect(changed.afterTotal).toBe(20000);
  expect(changed.rows).toEqual([{id:"L01",before:12000,after:10000},{id:"L02",before:8000,after:10000}]);
});
