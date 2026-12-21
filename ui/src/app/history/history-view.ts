import { Component, inject, OnInit, signal } from '@angular/core';
import { Router } from '@angular/router';
import { KaleidoClientError } from 'kaleido-client-js';

import { PriorAuthKaleidoClient } from '../kaleido/services/kaleido-client';
import { ProcessCoordinator } from '../process/services/process-coordinator';
import { PriorAuthRecordView } from './prior-auth-record-view';

@Component({
    selector: 'priorauth-history',
    standalone: true,
    template: `
        <section class="history">
            <header><div><span>Prior authorization</span><h1>History</h1>
                <p>Return to a request and continue from its current process state.</p></div>
                <button type="button" (click)="load()">Refresh</button></header>
            @if (loading()) { <p>Loading history…</p> }
            @if (error()) { <p role="alert">{{ error() }}</p> }
            @for (record of records(); track record.processId) {
                <article>
                    <div><strong>{{ record.memberDisplayName || 'Member not selected' }}</strong>
                        <p>{{ record.primaryProcedureDescription || record.primaryProcedureCode || 'Service not selected' }}</p>
                        <small>{{ record.status }} · {{ record.dateOfService || 'No service date' }}</small></div>
                    <button type="button" [disabled]="resuming() || record.status.toLowerCase() === 'submitted'"
                        (click)="resume(record)">Continue</button>
                </article>
            } @empty { @if (!loading() && !error()) { <p>No prior authorizations yet.</p> } }
        </section>
    `,
    styles: [`
        :host { display:block; font-family:var(--kaleido-font-sans); color:var(--kaleido-ink); }
        .history { max-width:70rem; margin:auto; }
        header, article { display:flex; justify-content:space-between; align-items:center; gap:1rem; }
        header { margin-bottom:1.5rem; } header span { color:var(--kaleido-indigo); font-weight:700; }
        header h1 { margin:.35rem 0; }
        header p, article p, small { color:var(--kaleido-slate); }
        article { background:white; border:1px solid #dce2f1; border-radius:1rem; padding:1rem 1.5rem; margin:.75rem 0; }
        button { background:var(--kaleido-navy); color:white; border:0; border-radius:.5rem; padding:.65rem 1.1rem; cursor:pointer; font:inherit; }
        button:disabled { opacity:.5; cursor:not-allowed; }
        button:focus-visible { outline:3px solid var(--kaleido-cyan); outline-offset:3px; }
        @media(max-width:600px) { header, article { align-items:start; flex-direction:column; } }
    `]
})
export class PriorAuthHistory implements OnInit {
    private readonly kaleido = inject(PriorAuthKaleidoClient).client;
    private readonly process = inject(ProcessCoordinator);
    private readonly router = inject(Router);
    readonly records = signal<PriorAuthRecordView[]>([]);
    readonly loading = signal(false);
    readonly resuming = signal(false);
    readonly error = signal<string | null>(null);

    ngOnInit(): void {
        void this.load();
    }

    async load(): Promise<void> {
        this.loading.set(true);
        this.error.set(null);
        try {
            const page = await this.kaleido.queryable('history', '1')
                .queryView<PriorAuthRecordView>('PriorAuthRecordQueryContextSource', 'PriorAuthRecordListViewSource', {
                    query: { page: { size: 50, offset: 0 } }
                });
            this.records.set(page.results);
        } catch (error) {
            this.error.set(error instanceof KaleidoClientError && error.status === 403
                ? 'You are not permitted to view history.' : 'Unable to load history.');
        } finally {
            this.loading.set(false);
        }
    }

    async resume(record: PriorAuthRecordView): Promise<void> {
        if (this.resuming()) return;
        this.resuming.set(true);
        this.error.set(null);
        try {
            await this.process.resume(record.processId, record.processorName, '1');
            await this.router.navigate(['/process', record.processId]);
        } catch {
            this.error.set(this.process.error() ?? 'Unable to resume this request.');
        } finally {
            this.resuming.set(false);
        }
    }
}
