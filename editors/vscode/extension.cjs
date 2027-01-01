const vscode = require("vscode");
const { LanguageClient } = require("vscode-languageclient/node");

let client;

async function activate(context) {
    const watchers = ["**/*.hp", "**/hotpotato.toml", "**/hotpotato.override.toml", "**/hotpotato.lock"]
        .map(pattern => vscode.workspace.createFileSystemWatcher(pattern));
    context.subscriptions.push(...watchers);

    async function start() {
        const command = vscode.workspace.getConfiguration("hotPotato").get("cliPath", "hotpotato");
        client = new LanguageClient("hot-potato", "Hot Potato", { command, args: ["lsp"] }, {
            documentSelector: [{ scheme: "file", language: "hot-potato" }],
            synchronize: { fileEvents: watchers },
        });
        try {
            await client.start();
        } catch (error) {
            vscode.window.showErrorMessage("Could not start Hot Potato: " + error.message +
                ". Install the CLI or set hotPotato.cliPath, then restart the language server.");
        }
    }

    context.subscriptions.push(vscode.commands.registerCommand("hotPotato.restartLanguageServer", async () => {
        if (client)
            await client.dispose();
        await start();
    }));
    await start();
}

async function deactivate() {
    if (client)
        await client.dispose();
    client = undefined;
}

module.exports = { activate, deactivate };
