import { HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';

import { AuthService } from './auth-service';
import { environment } from '../../environments/environment';

const trustedOrigins = new Set([
    ...environment.serviceRoutes.filter(route => route.key !== 'router').map(route => new URL(route.baseUrl).origin),
    new URL(environment.eventCollectorBaseUrl).origin
]);

export const authInterceptor: HttpInterceptorFn = (req, next) => {
    const token = inject(AuthService).token();

    if (!token || !trustedOrigins.has(new URL(req.url, location.href).origin)) {
        return next(req);
    }

    return next(
        req.clone({
            headers: req.headers.set('Authorization', `Bearer ${token}`)
        }));
};
