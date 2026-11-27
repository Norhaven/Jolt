import * as vscode from 'vscode';

/**
 * What a person has done that completes a step of the Get Started walkthrough. Each is a context key (e.g.
 * "jolt.walkthrough.openedPreview") that a step's completion event waits for.
 *
 * A step that completed when its button's command ran would move the walkthrough on to the next step straight away,
 * which takes the focus and so closes whatever the command asks (such as a transformer's name, or which one to
 * preview). Completing the step once the command has done its work avoids that.
 */
export type WalkthroughProgress = 'createdTransformer' | 'openedPreview' | 'createdMethodsFile' | 'refactored';

export function markWalkthroughProgress(progress: WalkthroughProgress): void {
	void vscode.commands.executeCommand('setContext', `jolt.walkthrough.${progress}`, true);
}
