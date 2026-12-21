import { Routes } from '@angular/router';

import { authGuard } from './auth/auth-guard';
import { LoginPage } from './auth/login-page';
import { LoginCallback } from './auth/login-callback';
import { Events } from './events/events';
import { PriorAuthHome } from './home/home';
import { PriorAuthHistory } from './history/history-view';
import { ProcessWorkspace } from './process/process-workspace';
import { RegistryView } from './registries/registry-view';

export const routes: Routes = [
    { path: 'login', component: LoginPage },
    { path: 'auth/callback', component: LoginCallback },
    { path: '', component: PriorAuthHome, canActivate: [authGuard] },
    { path: 'history', component: PriorAuthHistory, canActivate: [authGuard] },
    { path: 'events', component: Events, canActivate: [authGuard] },
    { path: 'process', redirectTo: '/', pathMatch: 'full' },
    { path: 'process/:processId', component: ProcessWorkspace, canActivate: [authGuard] },
    { path: 'registries', component: RegistryView, canActivate: [authGuard] },
    { path: 'registries/process', redirectTo: 'registries', pathMatch: 'full' },
    { path: 'registries/queryable', redirectTo: 'registries', pathMatch: 'full' }
];
