// Starts the published language server (server/, from npm run build-server) for tests of what it reads, such as the
// refactorings, which use the Jolt library's own tokenizer through it.
import { ChildProcess, spawn } from 'node:child_process';
import * as fs from 'node:fs';
import * as path from 'node:path';
import { createMessageConnection, MessageConnection, StreamMessageReader, StreamMessageWriter } from 'vscode-jsonrpc/node';
import { JoltExpression } from '../language/refactorings';

export const serverPath = path.join(__dirname, '..', '..', 'server', 'Jolt.LanguageServer.dll');

/** Why the tests that need the server are skipped, or false when it's built. */
export const skipWithoutServer: string | false = fs.existsSync(serverPath)
	? false
	: 'the language server isn\'t built (run npm run build-server)';

export interface JoltServer {
	/** Reads the expressions in the JSON strings at the given offsets of a transformer. */
	readExpressions(text: string, offsets: readonly number[]): Promise<(JoltExpression | null)[]>;
	stop(): Promise<void>;
}

export async function startServer(): Promise<JoltServer> {
	const process: ChildProcess = spawn('dotnet', [serverPath], { stdio: ['pipe', 'pipe', 'ignore'] });
	const connection: MessageConnection = createMessageConnection(new StreamMessageReader(process.stdout!), new StreamMessageWriter(process.stdin!));

	connection.listen();
	await connection.sendRequest('initialize', { processId: null, capabilities: {}, initializationOptions: {} });
	await connection.sendNotification('initialized', {});

	return {
		readExpressions: (text, offsets) => connection.sendRequest('jolt/expressionTokens', { textDocument: { uri: 'untitled:test' }, text, offsets }),
		stop: async () => {
			try {
				await connection.sendRequest('shutdown');
				await connection.sendNotification('exit');
			} finally {
				connection.dispose();
				process.kill();
			}
		}
	};
}
