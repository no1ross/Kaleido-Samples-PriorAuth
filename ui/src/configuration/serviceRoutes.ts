import { PriorAuthServiceRouteConfig } from './urlConfig';

type ServiceRouteOverride = Pick<PriorAuthServiceRouteConfig, 'baseUrl'> & Partial<Pick<PriorAuthServiceRouteConfig, 'registryPath'>>;

const serviceRouteTemplates = {
    member:        { key: 'member'        },
    referenceData: { key: 'referencedata' },
    codeSet:       { key: 'codeset'       },
    intake:        { key: 'intake'        },
    radiology:     { key: 'radiology'     },
    history:       { key: 'history'       },
    router:        { key: 'router', registryPath: '/router/registry' }
} satisfies Record<string, Omit<PriorAuthServiceRouteConfig, 'baseUrl'>>;

export function createServiceRoutes(
    overrides: {
        readonly member: ServiceRouteOverride;
        readonly referenceData: ServiceRouteOverride;
        readonly codeSet: ServiceRouteOverride;
        readonly intake: ServiceRouteOverride;
        readonly radiology: ServiceRouteOverride;
        readonly history: ServiceRouteOverride;
        readonly router: ServiceRouteOverride;
    }
): readonly PriorAuthServiceRouteConfig[] {
    return [
        { ...serviceRouteTemplates.member,        ...overrides.member        },
        { ...serviceRouteTemplates.referenceData,  ...overrides.referenceData },
        { ...serviceRouteTemplates.codeSet,        ...overrides.codeSet       },
        { ...serviceRouteTemplates.intake,         ...overrides.intake        },
        { ...serviceRouteTemplates.radiology,      ...overrides.radiology     },
        { ...serviceRouteTemplates.history,        ...overrides.history       },
        { ...serviceRouteTemplates.router,         ...overrides.router        }
    ];
}
