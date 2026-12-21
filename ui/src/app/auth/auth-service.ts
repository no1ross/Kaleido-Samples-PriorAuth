import { Injectable, signal } from '@angular/core';
import { InMemoryWebStorage, User, UserManager, WebStorageStateStore } from 'oidc-client-ts';

import { environment } from '../../environments/environment';

@Injectable({ providedIn: 'root' })
export class AuthService {
    private readonly manager = new UserManager({
        authority: environment.identity.authority,
        client_id: environment.identity.clientId,
        redirect_uri: `${location.origin}/auth/callback`,
        post_logout_redirect_uri: `${location.origin}/login`,
        response_type: 'code',
        scope: environment.identity.scope,
        userStore: new WebStorageStateStore({ store: new InMemoryWebStorage() }),
        stateStore: new WebStorageStateStore({ store: sessionStorage }),
        automaticSilentRenew: false
    });
    private readonly identity = signal<User | null>(null);
    private revision = 0;

    readonly token = signal<string | null>(null);
    readonly name = signal<string | null>(null);

    constructor() {
        // Restore only a valid in-memory user; returning to the application after a reload
        // requires the provider's own login flow instead of retaining bearer tokens on disk.
        this.manager.events.addUserLoaded(user => this.setUser(user));
        this.manager.events.addUserUnloaded(() => this.setUser(null));
    }

    async currentToken(): Promise<string | null> {
        const user = this.identity() ?? await this.manager.getUser();
        if (!user || user.expired) {
            this.setUser(null);
            if (user) await this.manager.removeUser();
            return null;
        }
        this.setUser(user);
        return user.access_token;
    }

    // The authorization-code exchange happens in the browser against the configured authority.
    login(): Promise<void> {
        return this.manager.signinRedirect();
    }

    async completeLogin(): Promise<void> {
        this.setUser(await this.manager.signinRedirectCallback());
    }

    async logout(): Promise<void> {
        this.setUser(null);
        await this.manager.signoutRedirect();
    }

    cacheScope(): string {
        return `${this.identity()?.profile.sub ?? 'anonymous'}:${this.revision}`;
    }

    private setUser(user: User | null): void {
        if (user?.access_token !== this.token()) {
            this.revision++;
        }
        this.identity.set(user);
        this.token.set(user?.access_token ?? null);
        this.name.set(user?.profile.preferred_username?.toString() ?? user?.profile.name ?? null);
    }
}
