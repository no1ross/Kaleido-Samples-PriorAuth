import { TestBed } from '@angular/core/testing';
import { ActivatedRouteSnapshot, provideRouter, Router, RouterStateSnapshot } from '@angular/router';
import { describe, expect, it, vi } from 'vitest';

import { AuthService } from './auth-service';
import { authGuard } from './auth-guard';

describe('authGuard', () => {
    async function check(token: string | null) {
        TestBed.configureTestingModule({
            providers: [provideRouter([]), {
                provide: AuthService,
                useValue: { currentToken: vi.fn().mockResolvedValue(token) }
            }]
        });
        return await TestBed.runInInjectionContext(() => authGuard(
            {} as ActivatedRouteSnapshot, {} as RouterStateSnapshot));
    }

    it('redirects anonymous callers to login', async () => {
        expect((await check(null) as ReturnType<Router['parseUrl']>).toString()).toBe('/login');
    });

    it('allows an authenticated caller', async () => {
        expect(await check('access-token')).toBe(true);
    });
});
