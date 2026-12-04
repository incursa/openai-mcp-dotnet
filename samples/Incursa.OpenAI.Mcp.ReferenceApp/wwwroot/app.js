const headers = {
  "X-Demo-User": "reference-user",
  "X-Demo-Tenant": "demo",
  "X-Demo-Scopes": "reference.read reference.write",
};

const status = document.querySelector("#status");
const projects = document.querySelector("#projects");

async function load() {
  const response = await fetch("/api/snapshot", { headers });
  if (!response.ok) {
    status.textContent = `Unable to load (${response.status}).`;
    return;
  }

  const snapshot = await response.json();
  status.textContent = `${snapshot.customers.length} customers · ${snapshot.projects.length} projects · ${snapshot.tasks.length} tasks`;
  projects.replaceChildren(...snapshot.projects.map(project => {
    const node = document.createElement("article");
    node.className = "project";
    const name = document.createElement("strong");
    name.textContent = project.name;
    const badge = document.createElement("span");
    badge.className = "badge";
    badge.textContent = project.status;
    node.append(name, badge);
    return node;
  }));

  // In ChatGPT/desktop the official MCP Apps bridge supplies host context.
  // OpenAI-specific app APIs stay in JavaScript; the .NET server publishes only wire metadata.
  if (globalThis.openai?.setModelContext) {
    globalThis.openai.setModelContext({
      content: [{ type: "text", text: `Viewing ${snapshot.projects.length} synthetic projects.` }],
    });
  }
}

load().catch(error => { status.textContent = error.message; });
