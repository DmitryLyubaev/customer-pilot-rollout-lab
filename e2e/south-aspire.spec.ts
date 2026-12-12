import { test, expect } from "@playwright/test";
import { hasCheckpoint, type Span } from "./south-aspire.js";

const attribute = (key:string, stringValue:string) => ({key,value:{stringValue}});
const operation = attribute("south.operation","change-204");
const visit = attribute("south.visit","RG-S-204");
const send = {
  name:"south.assignment.send", traceId:"original", spanId:"send",
  attributes:[visit,operation], status:{code:2}
};
const decision = {
  name:"south.partner.decision", traceId:"original", spanId:"decision",
  attributes:[operation,attribute("south.outcome","Applied")]
};
const lookup = {
  name:"south.assignment.lookup", traceId:"restart", spanId:"lookup", attributes:[visit,operation],
  links:[{traceId:"original",spanId:"send"}]
};
const recovery = {
  name:"south.assignment.recovered", traceId:"restart", spanId:"done",
  parentSpanId:"lookup", attributes:[operation]
};

function checkpoint(stage:"sent" | "recovered", ...spans:Span[]) {
  const resourceSpans = spans.map(span => ({scopeSpans:[{spans:[span]}]}));
  return hasCheckpoint({data:{resourceSpans}},"change-204",stage);
}

test("Aspire waits for the lost send and applied decision on the same operation and trace", () => {
  const unrelated = {...send,attributes:[visit,attribute("south.operation","change-203")]};
  expect(checkpoint("sent",unrelated,decision)).toBe(false);
  expect(checkpoint("sent",send)).toBe(false);
  expect(checkpoint("sent",send,{...decision,traceId:"other"})).toBe(false);
  expect(checkpoint("sent",send,{...decision,attributes:[operation,attribute("south.outcome","Refused")]})).toBe(false);
  expect(checkpoint("sent",{...send,status:{code:1}},decision)).toBe(false);
  expect(checkpoint("sent",unrelated,decision,send)).toBe(true);
});

test("Aspire requires one linked lookup with a recovery child after restart", () => {
  expect(checkpoint("recovered",send,decision)).toBe(false);
  expect(checkpoint("recovered",send,decision,{...lookup,links:[{traceId:"original",spanId:"other"}]},recovery)).toBe(false);
  expect(checkpoint("recovered",send,decision,lookup,{...recovery,parentSpanId:"other"})).toBe(false);
  expect(checkpoint("recovered",send,decision,lookup,recovery,{...send,spanId:"resend"})).toBe(false);
  expect(checkpoint("recovered",send,decision,lookup,recovery)).toBe(true);
});
