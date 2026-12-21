import { Component, inject, signal } from '@angular/core';
import { Router } from '@angular/router';

import { AuthService } from './auth-service';

@Component({
    selector: 'priorauth-login-callback',
    template: `<section aria-live="polite">{{ error() ?? 'Completing sign-in…' }}</section>`,
    styles: [':host { display: grid; place-items: center; min-height: 80vh; color: var(--kaleido-ink); }']
})
export class LoginCallback {
    private readonly auth = inject(AuthService);
    private readonly router = inject(Router);
    readonly error = signal<string | null>(null);

    constructor() {
        void this.complete();
    }

    private async complete(): Promise<void> {
        try {
            await this.auth.completeLogin();
            await this.router.navigateByUrl('/');
        } catch {
            this.error.set('Sign-in could not be completed. Return to the sign-in page and try again.');
        }
    }
}
