import { effect, inject, Injectable, isDevMode } from '@angular/core';
import { createConsoleLogger, KaleidoClient } from 'kaleido-client-js';

import { environment } from '../../../environments/environment';
import { AuthService } from '../../auth/auth-service';

@Injectable({ providedIn: 'root' })
export class PriorAuthKaleidoClient {
    private readonly auth = inject(AuthService);
    readonly client = new KaleidoClient({
        routing: {
            mode: 'direct',
            targets: environment.serviceRoutes
                .filter(route => route.key !== 'router')
                .map(route => ({ serviceName: route.key, serviceVersion: '1', origin: route.baseUrl }))
        },
        allowInsecureHttp: environment.serviceRoutes.some(route =>
            route.key !== 'router' && route.baseUrl.startsWith('http://')),
        logger: createConsoleLogger({ level: isDevMode() ? 'debug' : 'info' }),
        credentials: async () => {
            const token = await this.auth.currentToken();
            if (!token) {
                throw new Error('Sign in before calling a Kaleido service.');
            }
            return { authorization: `Bearer ${token}`, cacheScope: this.auth.cacheScope() };
        }
    });

    constructor() {
        effect(() => {
            this.auth.token();
            this.client.registry.invalidate();
        });
    }
}
