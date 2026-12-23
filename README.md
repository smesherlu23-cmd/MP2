# MP2

## Context Mode for coding agents

[Context Mode](https://github.com/mksglu/context-mode) is an optional **local coding-agent plugin** that reduces the amount of large tool output fed into an agent's context window. It does not modify the runtime behavior of MP2, and it cannot be activated merely by adding a file to this GitHub repository.

### Requirements

- Node.js **24.15.0 or later**.
- A supported coding agent (Codex, Claude Code, Gemini CLI, VS Code Copilot, etc.).
- On Windows, install Git for Windows to support shell operations.

### Setup for Codex

Run **locally**, on the computer where Codex operates:

```sh
codex plugin marketplace add mksglu/context-mode
codex plugin add context-mode@context-mode
npm i -g context-mode
context-mode setup --agents codex
```

Restart Codex, then verify:

```sh
context-mode doctor --agents codex
codex mcp list
```

`context-mode` should be enabled in the MCP list. The hooks must be trusted for them to work. Use `/ctx-doctor` inside Codex.

### Other coding agents

Follow the respective instructions in [Context Mode installation guide](https://github.com/mksglu/context-mode/blob/main/install.md). For example, Claude Code:

```sh
claude plugin marketplace add mksglu/context-mode
claude plugin install context-mode@context-mode
```

The plugin is installed in your **agent's environment**, not deployed as an MP2 application dependency. Do not copy the plugin's source into MP2 or add it as a production dependency solely to save agent tokens.

### Coding reliability

Context Mode is a context-management aid, not a substitute for tests or code review. Continue to run the project's lint, typecheck, and automated tests as they are introduced. To avoid missing diagnostic details, inspect full error logs when a summarized result is inconclusive. Token savings are not guaranteed and may vary by task.

### Remove from Codex

```sh
context-mode setup --remove --agents codex
codex plugin remove context-mode@context-mode
npm rm -g context-mode
```

Refer to the [Codex-specific instructions](https://github.com/mksglu/context-mode/blob/main/docs/install/codex.md) for the latest installation and hook-trust procedure.
