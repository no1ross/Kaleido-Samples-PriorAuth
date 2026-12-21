import { provideHttpClient, withInterceptors, HttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';

import { AuthService } from './auth-service';
import { authInterceptor } from './auth-interceptor';

describe('authInterceptor', () => {
    it('only sends the bearer token to configured service origins', () => {
        TestBed.configureTestingModule({
            providers: [
                provideHttpClient(withInterceptors([authInterceptor])),
                provideHttpClientTesting(),
                { provide: AuthService, useValue: { token: signal('test-token') } }
            ]
        });
        const http = TestBed.inject(HttpClient);
        const requests = TestBed.inject(HttpTestingController);
        http.get('https://localhost:8084/registry').subscribe();
        http.get('https://localhost:8086/events').subscribe();
        http.get('http://localhost:8180/realms/priorauth/.well-known/openid-configuration').subscribe();
        http.get('https://untrusted.example/registry').subscribe();

        expect(requests.expectOne('https://localhost:8084/registry').request.headers.get('Authorization'))
            .toBe('Bearer test-token');
        expect(requests.expectOne('https://localhost:8086/events').request.headers.get('Authorization'))
            .toBe('Bearer test-token');
        expect(requests.expectOne('http://localhost:8180/realms/priorauth/.well-known/openid-configuration').request.headers.has('Authorization'))
            .toBe(false);
        expect(requests.expectOne('https://untrusted.example/registry').request.headers.has('Authorization'))
            .toBe(false);
        requests.verify();
    });
});
