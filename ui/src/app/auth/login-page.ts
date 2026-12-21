import { Component, inject, signal } from '@angular/core';
import { AuthService } from './auth-service';

@Component({
    selector: 'priorauth-login',
    template: `
        <section class="login-page">
            <div class="login-card">
                <img src="/kaleido-mark.svg" alt="Kaleido" width="64" height="64" />
                <span class="eyebrow">Kaleido · Prior Authorization</span>
                <h1>Welcome to PriorAuth</h1>
                <p>Sign in to start or continue a prior authorization. Your available actions come from the process, not a preset wizard.</p>
                @if (error()) { <p role="alert">{{ error() }}</p> }
                <button type="button" [disabled]="loading()" (click)="signIn()">
                    {{ loading() ? 'Redirecting…' : 'Sign in' }}
                </button>
            </div>
        </section>
    `,
    styles: [`
        :host { display: block; min-height: 100vh; background: linear-gradient(135deg, var(--kaleido-midnight), var(--kaleido-navy-2)); }
        .login-page { min-height: 100vh; display: grid; place-items: center; padding: 1.5rem; }
        .login-card { max-width: 30rem; border-radius: 1.5rem; padding: 2.5rem; background: var(--kaleido-white); color: var(--kaleido-ink); box-shadow: 0 30px 80px #080c1b88; }
        .eyebrow { display: block; margin-top: 1rem; color: var(--kaleido-indigo); font-weight: 700; letter-spacing: .06em; text-transform: uppercase; }
        h1 { margin: .8rem 0; font-size: clamp(2rem, 4vw, 3rem); }
        p { line-height: 1.6; color: var(--kaleido-slate); }
        button { margin-top: 1.25rem; border: 0; border-radius: .75rem; padding: .85rem 1.4rem; background: var(--kaleido-navy); color: white; font: inherit; font-weight: 700; cursor: pointer; }
        button:focus-visible { outline: 3px solid var(--kaleido-cyan); outline-offset: 3px; }
    `]
})
export class LoginPage {
    private readonly auth = inject(AuthService);
    readonly loading = signal(false);
    readonly error = signal<string | null>(null);

    async signIn(): Promise<void> {
        this.loading.set(true);
        try {
            await this.auth.login();
        } catch {
            this.error.set('Sign-in could not start. Please try again.');
            this.loading.set(false);
        }
    }
}
