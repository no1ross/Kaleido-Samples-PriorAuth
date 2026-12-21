import { createServiceRoutes } from '../configuration/serviceRoutes';
import { PriorAuthUiEnvironment } from './environment.model';

export const environment: PriorAuthUiEnvironment = {
    apiMode: 'direct',
    routerBaseUrl: 'http://localhost:8080',
    eventCollectorBaseUrl: 'https://localhost:8086',
    identity: {
        authority: 'http://localhost:8180/realms/priorauth',
        clientId: 'priorauth-ui',
        scope: 'openid profile email'
    },
    serviceRoutes: createServiceRoutes({
        member: { baseUrl: 'https://localhost:8084' },
        referenceData: { baseUrl: 'https://localhost:8081' },
        codeSet: { baseUrl: 'https://localhost:8082' },
        intake: { baseUrl: 'https://localhost:8085' },
        radiology: { baseUrl: 'https://localhost:8088' },
        history: { baseUrl: 'https://localhost:8089' },
        router: { baseUrl: 'http://localhost:8080' }
    })
};
