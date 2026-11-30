// Entry point of the assistant driver, loaded by index.html as a module.
// 99-AgentBoot.js imports every feature module, so the import graph IS the load order: ESM executes
// each dependency depth-first before the importing file's body, and paths resolve against this file's
// own URL. No injected markup, no parser blocking, no hand-maintained script list.
import './agent/99-AgentBoot.js';
