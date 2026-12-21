import { Component, inject, OnInit, signal } from '@angular/core';
import { RegistryDocument } from 'kaleido-client-js';

import { PriorAuthKaleidoClient } from '../kaleido/services/kaleido-client';
import { environment } from '../../environments/environment';

interface RegistryEntry {
    name: string;
    document: RegistryDocument | null;
    error: string | null;
}

@Component({
    selector: 'priorauth-registry-view',
    standalone: true,
    template: `
        <section class="registry">
            <header><div><span>Discoverability</span><h1>Capability registry</h1>
                <p>Each Direct service publishes the processes and queries visible to this caller.</p></div>
                <button type="button" (click)="refresh()">Refresh</button></header>
            @if (loading()) { <p>Reading caller-filtered registries…</p> }
            @for (entry of entries(); track entry.name) {
                <article><h2>{{ entry.name }}</h2>
                    @if (entry.error) { <p role="alert">{{ entry.error }}</p> }
                    @for (service of entry.document?.services ?? []; track service.id.name) {
                        <p>Version {{ service.id.version }} · {{ service.availability.status }}</p>
                        @for (process of service.processes; track process.id) {
                            <details><summary>Process: {{ process.displayName ?? process.id }} ({{ process.steps.length }} steps)</summary>
                                @for (step of process.steps; track step.id) {
                                    <p><strong>{{ step.displayName ?? step.id }}</strong> — {{ step.description }}</p>
                                }
                            </details>
                        }
                        @for (query of service.queryables; track query.id) {
                            <details><summary>Query: {{ query.displayName ?? query.id }}</summary>
                                <p>{{ query.description }}</p>
                                @for (view of query.views; track view.id) { <p>View: {{ view.displayName ?? view.id }}</p> }
                            </details>
                        }
                    } @empty {
                        @if (entry.document) { <p>No capabilities are visible to this account.</p> }
                    }
                </article>
            }
        </section>
    `,
    styles: [`
        :host { display:block; font-family:var(--kaleido-font-sans); color:var(--kaleido-ink); }
        .registry { max-width:70rem; margin:auto; } header { display:flex; justify-content:space-between; gap:1rem; align-items:center; }
        header span { color:var(--kaleido-indigo); font-weight:700; } header p { color:var(--kaleido-slate); }
        article { padding:1.4rem; margin:1rem 0; background:white; border-radius:1rem; border:1px solid #dce2f1; }
        details { padding:.8rem; border-top:1px solid var(--kaleido-mist); }
        summary { cursor:pointer; font-weight:700; } details p { line-height:1.5; }
        button { background:var(--kaleido-navy); color:white; border:0; border-radius:.6rem; padding:.7rem 1.2rem; font:inherit; cursor:pointer; }
        button:focus-visible, summary:focus-visible { outline:3px solid var(--kaleido-cyan); outline-offset:3px; }
        @media(max-width:600px) { header { align-items:start; flex-direction:column; } }
    `]
})
export class RegistryView implements OnInit {
    private readonly client = inject(PriorAuthKaleidoClient).client;
    readonly entries = signal<RegistryEntry[]>([]);
    readonly loading = signal(false);

    ngOnInit(): void {
        void this.refresh();
    }

    async refresh(): Promise<void> {
        this.loading.set(true);
        const entries = await Promise.all(environment.serviceRoutes
            .filter(route => route.key !== 'router')
            .map(async route => {
                try {
                    const response = await this.client.registry.get({ serviceName: route.key, version: '1' });
                    return { name: route.key, document: response.value, error: null } satisfies RegistryEntry;
                } catch (error) {
                    return { name: route.key, document: null,
                        error: error instanceof Error ? error.message : 'Registry unavailable.' } satisfies RegistryEntry;
                }
            }));
        this.entries.set(entries);
        this.loading.set(false);
    }
}
