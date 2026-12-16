export type StudyAttempt = {
  task:string; variant:"unassisted"|"assisted"; correct:boolean; steps:number; rework:number; elapsedMs:number;
};

export function summarizeStudy(attempts:StudyAttempt[]) {
  return [...new Set(attempts.map(item=>item.task))].map(task=>{
    const pair=attempts.filter(item=>item.task===task);
    const unassisted=pair.find(item=>item.variant==="unassisted");
    const assisted=pair.find(item=>item.variant==="assisted");
    if(pair.length!==2 || !unassisted || !assisted)
      throw new Error("Record two matched variants per task.");
    const deltas={
      steps:assisted.steps-unassisted.steps,
      rework:assisted.rework-unassisted.rework,
      elapsedMs:assisted.elapsedMs-unassisted.elapsedMs,
    };
    const adverse=[
      !assisted.correct && unassisted.correct ? "Correctness" : "",
      deltas.steps>0 ? "Steps" : "",
      deltas.rework>0 ? "Rework" : "",
      deltas.elapsedMs>0 ? "Time" : "",
    ].filter(Boolean);
    return {task,unassisted,assisted,deltas,adverse};
  });
}
