import { PriorAuthServiceRouteConfig } from '../configuration/urlConfig';

export type PriorAuthApiMode = 'router' | 'direct';

export interface PriorAuthUiEnvironment {
    readonly apiMode: PriorAuthApiMode;
    readonly routerBaseUrl: string;
    readonly eventCollectorBaseUrl: string;
    readonly serviceRoutes: readonly PriorAuthServiceRouteConfig[];
    readonly identity: { readonly authority: string; readonly clientId: string; readonly scope: string };
}
