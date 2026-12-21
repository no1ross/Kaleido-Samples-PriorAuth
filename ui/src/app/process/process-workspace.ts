import { Component, computed, effect, inject, OnDestroy, OnInit, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router } from '@angular/router';
import { ValueSchema } from 'kaleido-client-js';

import { InformationResponseItem } from '../kaleido/models/information-request';
import { PriorAuthKaleidoClient } from '../kaleido/services/kaleido-client';
import { InformationRequestForm } from './information-request-form';
import { ProcessCoordinator } from './services/process-coordinator';
import { lookupForStep } from './services/priorauth-lookups';

type SearchResult = Record<string, unknown>;

@Component({
    selector: 'priorauth-process-workspace',
    standalone: true,
    imports: [FormsModule, InformationRequestForm],
    template: `
        <section class="workspace">
            <header class="workspace__head">
                <div><span class="eyebrow">Prior authorization · {{ process.active()?.serviceName ?? 'Loading' }}</span>
                    <h1>Follow your process</h1>
                    <p>Only the steps this request currently offers can be completed.</p>
                    <small>Process ID: {{ process.active()?.processId }}</small>
                </div>
                <button type="button" class="quiet" (click)="goHome()">Leave process</button>
            </header>
            @if (process.error()) { <p role="alert" class="error">{{ process.error() }}</p> }
            @if (process.active()?.notice; as notice) { <p role="status" class="notice">{{ notice.message }}</p> }
            @if (process.pending() && !process.active()) { <p>Loading the current state…</p> }
            @if (process.active(); as active) {
                <div class="workspace__grid">
                    <nav class="actions" aria-label="Available actions">
                        <h2>{{ active.requiredStep ? 'Required next' : 'Available actions' }}</h2>
                        @for (step of process.nextSteps(); track step.name) {
                            <button type="button" [class.active]="selected() === step.name"
                                [disabled]="!step.definition || process.pending()" (click)="choose(step.name)">
                                {{ step.definition?.displayName ?? step.name }}
                            </button>
                            @if (!step.definition) { <p>This action is not available to your account.</p> }
                        } @empty { <p>No further actions are available for this request.</p> }
                        <button type="button" class="quiet" (click)="refresh()">Refresh state</button>
                    </nav>
                    <article class="step">
                        @if (selectedDefinition(); as definition) {
                            <span class="eyebrow">{{ active.requiredStep ? 'Required step' : 'Selected step' }}</span>
                            <h2>{{ definition.displayName ?? definition.id }}</h2>
                            <p>{{ definition.description }}</p>
                            @if (active.informationRequest && active.requiredStep === definition.id) {
                                <priorauth-information-request-form [request]="active.informationRequest"
                                    [isSubmitting]="process.pending()" [submitLabel]="'Continue'"
                                    (submitted)="answer($event)" />
                            } @else {
                                @if (lookup(); as lookup) {
                                    <div class="lookup">
                                        <label for="lookup-search">{{ lookup.title }}</label>
                                        <div class="lookup__search">
                                            <input id="lookup-search" type="search" autocomplete="off" [ngModel]="searchText"
                                                (ngModelChange)="onSearchTextChanged($event)" (keydown)="onSearchKeydown($event)"
                                                role="combobox" aria-autocomplete="list" aria-controls="lookup-results"
                                                aria-describedby="lookup-hint" [attr.aria-expanded]="searchResults().length > 0"
                                                [attr.aria-activedescendant]="activeResult() >= 0 ? 'lookup-result-' + activeResult() : null"
                                                placeholder="Search by name or code" />
                                        </div>
                                        <small id="lookup-hint">Type at least two characters to search.</small>
                                        @if (searching()) { <p role="status">Searching…</p> }
                                        @if (searchError()) { <p role="alert" class="error">{{ searchError() }}</p> }
                                        @if (searchCompleted() && !searchResults().length) { <p role="status">No matching results.</p> }
                                        <div id="lookup-results" role="listbox" [attr.aria-label]="lookup.title + ' results'" class="lookup__results">
                                            @for (record of searchResults(); track $index) {
                                                <button type="button" class="result" role="option" [id]="'lookup-result-' + $index"
                                                    [attr.aria-selected]="activeResult() === $index" (click)="chooseResult(record)">
                                                    <strong>{{ displayValues(record, lookup.displayFields.slice(0, 1)) }}</strong>
                                                    <span>{{ displayValues(record, lookup.displayFields.slice(1)) }}</span>
                                                </button>
                                            }
                                        </div>
                                    </div>
                                }
                                <form (ngSubmit)="submit()">
                                    @for (field of definition.inputs ?? []; track field.id) {
                                        @if (!lookup()?.fields?.[field.id] || values[field.id] !== undefined) {
                                            <label [for]="field.id">{{ field.displayName ?? field.id }}
                                                @if (field.presence.required) { <span aria-label="required">*</span> }
                                            </label>
                                            @if (choices(field.schema).length) {
                                                <select [id]="field.id" [name]="field.id" [(ngModel)]="values[field.id]">
                                                    <option value="">Select one</option>
                                                    @for (option of choices(field.schema); track option.value) {
                                                        <option [value]="option.value">{{ option.label }}</option>
                                                    }
                                                </select>
                                            } @else if (field.schema.type === 'boolean') {
                                                <select [id]="field.id" [name]="field.id" [(ngModel)]="values[field.id]">
                                                    <option value="">Select one</option><option value="true">Yes</option><option value="false">No</option>
                                                </select>
                                            } @else {
                                                <input [id]="field.id" [name]="field.id"
                                                    [type]="field.schema.format === 'date' ? 'date' : 'text'"
                                                    [required]="field.presence.required" [(ngModel)]="values[field.id]" />
                                            }
                                            @if (field.description) { <small>{{ field.description }}</small> }
                                        }
                                    }
                                    <button type="submit" [disabled]="process.pending() || !canContinue()">{{ process.pending() ? 'Saving…' : 'Continue' }}</button>
                                </form>
                            }
                        } @else { <h2>Choose an available action</h2> }
                        @if (active.lastResponse) {
                            <details><summary>Latest step result</summary><pre>{{ format(active.lastResponse) }}</pre></details>
                        }
                    </article>
                </div>
            }
        </section>
    `,
    styles: [`
        :host { display: block; color: var(--kaleido-ink); font-family: var(--kaleido-font-sans); }
        .workspace { max-width: 78rem; margin: auto; }
        .workspace__head { display: flex; justify-content: space-between; gap: 1rem; align-items: start; padding: 1.5rem 0; }
        .workspace__head h1 { font-size: clamp(1.7rem, 3vw, 2.5rem); margin: .5rem 0; }
        .workspace__head p { color: var(--kaleido-slate); }
        .eyebrow { color: var(--kaleido-indigo); font-size: .85rem; font-weight: 700; text-transform: uppercase; letter-spacing: .06em; }
        .workspace__grid { display: grid; grid-template-columns: minmax(14rem, 1fr) minmax(0, 2.4fr); gap: 1.25rem; }
        .actions, .step { padding: 1.5rem; background: white; border: 1px solid #dce2f1; border-radius: 1rem; }
        .actions h2, .step h2 { margin: 0 0 1rem; }
        .actions button { display: block; width: 100%; text-align: left; margin: .5rem 0; }
        button { padding: .7rem 1rem; border: 1px solid var(--kaleido-indigo); border-radius: .6rem; background: var(--kaleido-navy); color: white; cursor: pointer; font: inherit; }
        button.active { background: var(--kaleido-indigo); }
        button:disabled { opacity: .5; cursor: not-allowed; }
        button:focus-visible, input:focus-visible, select:focus-visible { outline: 3px solid var(--kaleido-cyan); outline-offset: 2px; }
        button.quiet { background: transparent; color: var(--kaleido-ink); border-color: #ccd6ef; }
        .lookup { margin: 1.5rem 0; }
        .lookup__search input { width: 100%; }
        .lookup__results { max-height: 18rem; overflow-y: auto; }
        .result { width: 100%; display: grid; gap: .2rem; margin: .5rem 0; text-align: left; background: var(--kaleido-mist); color: var(--kaleido-ink); border-color: #ccd6ef; }
        .result span { color: var(--kaleido-slate); }
        .result[aria-selected="true"] { outline: 2px solid var(--kaleido-cyan); }
        form { display: grid; gap: .5rem; max-width: 35rem; }
        form label { margin-top: .8rem; font-weight: 700; }
        input, select { padding: .7rem; border: 1px solid #aebbd3; border-radius: .5rem; font: inherit; }
        small { color: var(--kaleido-slate); }
        form button { justify-self: start; margin-top: 1rem; }
        .error { color: #a02335; } .notice { padding: 1rem; border-left: 4px solid var(--kaleido-blue); background: white; }
        pre { white-space: pre-wrap; overflow-wrap: anywhere; }
        @media (max-width: 760px) { .workspace__grid { grid-template-columns: 1fr; } .workspace__head { flex-direction: column; } }
    `]
})
export class ProcessWorkspace implements OnInit, OnDestroy {
    readonly process = inject(ProcessCoordinator);
    private readonly kaleido = inject(PriorAuthKaleidoClient).client;
    private readonly router = inject(Router);
    private readonly route = inject(ActivatedRoute);
    readonly selected = signal<string | null>(null);
    readonly searching = signal(false);
    readonly searchError = signal<string | null>(null);
    readonly searchResults = signal<SearchResult[]>([]);
    readonly searchCompleted = signal(false);
    readonly activeResult = signal(-1);
    readonly selectedDefinition = computed(() => this.process.nextSteps().find(item =>
        item.name === this.selected())?.definition ?? null);
    readonly lookup = computed(() => {
        const step = this.selectedDefinition();
        return step ? lookupForStep(step) : null;
    });
    searchText = '';
    values: Record<string, string> = {};
    private readonly selections = new Map<string, SearchResult>();
    private dateOfService = new Date().toISOString().slice(0, 10);
    private searchTimer: ReturnType<typeof setTimeout> | null = null;
    private searchAbort: AbortController | null = null;
    private searchRevision = 0;

    constructor() {
        effect(() => {
            const required = this.process.active()?.requiredStep;
            if (required) this.choose(required);
        });
    }

    async ngOnInit(): Promise<void> {
        const id = this.route.snapshot.paramMap.get('processId');
        if (!id) return;
        if (this.process.active()?.processId !== id) {
            try { await this.process.resume(id); } catch (error) { this.showFailure(error); }
        }
    }

    ngOnDestroy(): void {
        this.cancelSearch();
    }

    choose(name: string): void {
        if (this.selected() === name) return;
        this.cancelSearch();
        this.selected.set(name);
        this.values = {};
        const step = this.process.step(name);
        const lookup = step && lookupForStep(step);
        const selected = lookup && this.selections.get(lookup.group);
        for (const input of step?.inputs ?? []) {
            const valueField = lookup?.fields[input.id];
            if (selected && valueField) {
                this.values[input.id] = String(this.fieldValue(selected, valueField) ?? '');
            }
            if (input.id === 'dateOfService') this.values[input.id] = this.dateOfService;
        }
        this.searchResults.set([]);
        this.searchCompleted.set(false);
        this.searchText = '';
    }

    async refresh(): Promise<void> {
        const active = this.process.active();
        if (!active) return;
        try { await this.process.resume(active.processId, active.serviceName, active.version); }
        catch (error) { this.showFailure(error); }
    }

    async submit(): Promise<void> {
        const name = this.selected();
        if (!name) return;
        const inputs = this.selectedDefinition()?.inputs ?? [];
        if (inputs.some(field => field.presence.required && !this.values[field.id])) {
            this.searchError.set('Complete every required field or select a search result.');
            return;
        }
        const payload = Object.fromEntries(inputs.filter(field => this.values[field.id] !== undefined && this.values[field.id] !== '')
            .map(field => [field.id, field.schema.type === 'boolean' ? this.values[field.id] === 'true'
                : field.schema.type === 'integer' ? Number(this.values[field.id]) : this.values[field.id]]));
        if (this.values['dateOfService']) this.dateOfService = this.values['dateOfService'];
        try { await this.process.execute(name, payload); }
        catch (error) { this.showFailure(error); }
    }

    async answer(items: InformationResponseItem[]): Promise<void> {
        const active = this.process.active();
        if (!active?.requiredStep || !active.informationRequest) return;
        try {
            await this.process.execute(active.requiredStep, {
                informationRequestId: active.informationRequest.informationRequestId,
                exchangeId: active.informationRequest.exchangeId, items
            });
        } catch (error) { this.showFailure(error); }
    }

    onSearchTextChanged(text: string): void {
        this.cancelSearch();
        this.searchText = text;
        this.searchResults.set([]);
        this.searchCompleted.set(false);
        this.activeResult.set(-1);
        this.searchError.set(null);
        const lookup = this.lookup();
        if (lookup) {
            this.selections.delete(lookup.group);
            for (const input of Object.keys(lookup.fields)) delete this.values[input];
        }
        const term = text.trim();
        if (term.length < 2) return;
        const revision = this.searchRevision;
        this.searchTimer = setTimeout(() => {
            this.searchTimer = null;
            void this.search(term, revision);
        }, 250);
    }

    onSearchKeydown(event: KeyboardEvent): void {
        const results = this.searchResults();
        if (event.key === 'Escape') {
            this.cancelSearch();
            this.searchResults.set([]);
            this.searchCompleted.set(false);
            this.activeResult.set(-1);
        } else if (results.length && ['ArrowDown', 'ArrowUp', 'Enter'].includes(event.key)) {
            event.preventDefault();
            if (event.key === 'Enter') this.chooseResult(results[this.activeResult() < 0 ? 0 : this.activeResult()]);
            else this.activeResult.set((this.activeResult() + (event.key === 'ArrowDown' ? 1 : -1) + results.length) % results.length);
        }
    }

    canContinue(): boolean {
        const lookup = this.lookup();
        return !lookup || this.selections.has(lookup.group);
    }

    private async search(term: string, revision: number): Promise<void> {
        const lookup = this.lookup();
        const active = this.process.active();
        if (!lookup || !active || revision !== this.searchRevision) return;
        const controller = new AbortController();
        this.searchAbort = controller;
        this.searching.set(true);
        try {
            const source = this.kaleido.queryable(lookup.serviceName, lookup.serviceVersion);
            const options = {
                processId: active.processId,
                signal: controller.signal,
                query: { searchText: term, page: { size: 10, offset: 0 } },
                ...(lookup.serviceName === 'radiology' ? { parameters: { processId: active.processId } } : {})
            };
            const result = lookup.view
                ? await source.queryView<SearchResult>(lookup.source, lookup.view, options)
                : await source.querySource<SearchResult, { processId: string }>(lookup.source, options);
            if (revision === this.searchRevision) {
                this.searchResults.set(result.results);
                this.searchCompleted.set(true);
            }
        } catch {
            if (!controller.signal.aborted && revision === this.searchRevision) {
                this.searchError.set('The search could not be completed. Please try again.');
            }
        } finally {
            if (revision === this.searchRevision) {
                this.searchAbort = null;
                this.searching.set(false);
            }
        }
    }

    private cancelSearch(): void {
        this.searchRevision++;
        if (this.searchTimer) clearTimeout(this.searchTimer);
        this.searchTimer = null;
        this.searchAbort?.abort();
        this.searchAbort = null;
        this.searching.set(false);
    }

    chooseResult(record: SearchResult): void {
        const lookup = this.lookup();
        if (!lookup) return;
        this.cancelSearch();
        this.selections.set(lookup.group, record);
        for (const [input, field] of Object.entries(lookup.fields)) {
            this.values[input] = String(this.fieldValue(record, field) ?? '');
        }
        this.searchText = this.displayValues(record, lookup.displayFields);
        this.searchResults.set([]);
        this.searchCompleted.set(false);
        this.activeResult.set(-1);
    }

    fieldValue(record: SearchResult, field: string): unknown {
        return record[field[0].toLowerCase() + field.slice(1)] ?? record[field];
    }

    displayValues(record: SearchResult, fields: string[]): string {
        return fields.map(field => this.fieldValue(record, field))
            .filter(value => value !== undefined && value !== null && value !== '')
            .map(String).join(' · ');
    }

    choices(schema: ValueSchema): Array<{ value: string; label: string }> {
        return (schema.allowedValues ?? []).map(option => ({
            value: String(option.stringValue ?? option.numericValue ?? option.booleanValue ?? ''),
            label: option.displayName ?? option.id ?? String(option.stringValue ?? option.numericValue ?? option.booleanValue ?? '')
        }));
    }

    format(value: unknown): string {
        return JSON.stringify(value, null, 2);
    }

    goHome(): void {
        void this.router.navigate(['/']);
    }

    private showFailure(error: unknown): void {
        this.process.error.set(this.process.error() ??
            (error instanceof Error ? error.message : 'The request could not be completed.'));
    }
}
