import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { PriorAuthKaleidoClient } from '../kaleido/services/kaleido-client';
import { ProcessWorkspace } from './process-workspace';
import { ProcessCoordinator } from './services/process-coordinator';

const step = {
    id: 'CaptureRequestedServiceStep', displayName: 'Capture requested service', description: 'Choose a code',
    inputs: [
        { id: 'codeValue', displayName: 'Requested service', presence: { required: true }, schema: { type: 'string' },
            valueSource: { lookup: { service: { name: 'codeset', version: '1' }, queryable: 'ProcedureCodeQueryContextSource',
                valueField: 'codeValue', displayFields: ['codeValue', 'shortDescription', 'codeSystem'], group: 'procedure' } } },
        { id: 'codeSystem', displayName: 'Code system', presence: { required: true }, schema: { type: 'string' },
            valueSource: { lookup: { service: { name: 'codeset', version: '1' }, queryable: 'ProcedureCodeQueryContextSource',
                valueField: 'codeSystem', displayFields: [], group: 'procedure' } } }
    ]
};

async function render(querySource = vi.fn().mockResolvedValue({
    results: [{ codeValue: '72141', shortDescription: 'MRI spinal canal', codeSystem: 'cpt' }],
    totalCount: 1, offset: 0, pageSize: 10
})) {
    const process = {
        active: signal({ processId: 'c3333333-3333-4333-8333-333333333333', serviceName: 'intake', version: '1',
            requiredStep: null, informationRequest: null, availableSteps: [step.id], notice: null, lastResponse: null }),
        nextSteps: signal([{ name: step.id, definition: step }]),
        pending: signal(false), error: signal(null), step: vi.fn().mockReturnValue(step),
        execute: vi.fn().mockResolvedValue(undefined)
    };
    await TestBed.configureTestingModule({
        imports: [ProcessWorkspace],
        providers: [provideRouter([]),
            { provide: ProcessCoordinator, useValue: process },
            { provide: PriorAuthKaleidoClient, useValue: { client: {
                queryable: vi.fn().mockReturnValue({ querySource })
            } } }]
    }).compileComponents();
    const fixture = TestBed.createComponent(ProcessWorkspace);
    fixture.detectChanges();
    fixture.componentInstance.choose(step.id);
    fixture.detectChanges();
    const input = fixture.nativeElement.querySelector('#lookup-search') as HTMLInputElement;
    return { fixture, input, querySource, process };
}

function type(input: HTMLInputElement, text: string): void {
    input.value = text;
    input.dispatchEvent(new Event('input', { bubbles: true }));
}

describe('ProcessWorkspace procedure lookup', () => {
    beforeEach(() => vi.useFakeTimers());
    afterEach(() => vi.useRealTimers());

    it('searches as text reaches two characters without a Search button', async () => {
        const { fixture, input, querySource } = await render();
        type(input, 'm');
        await vi.advanceTimersByTimeAsync(400);
        expect(querySource).not.toHaveBeenCalled();

        type(input, 'mr');
        await vi.advanceTimersByTimeAsync(300);
        expect(querySource).toHaveBeenCalledTimes(1);
        expect(querySource.mock.calls[0][1].query.searchText).toBe('mr');
        fixture.detectChanges();
        expect(fixture.nativeElement.querySelector('.lookup__search button')).toBeNull();
    });

    it('shows readable Registry-described suggestions and waits for Continue after selection', async () => {
        const { fixture, input, process } = await render();
        const continueButton = fixture.nativeElement.querySelector('form button[type="submit"]') as HTMLButtonElement;
        expect(continueButton.disabled).toBe(true);
        type(input, 'mri');
        await vi.advanceTimersByTimeAsync(300);
        fixture.detectChanges();

        const result = fixture.nativeElement.querySelector('.lookup .result') as HTMLButtonElement;
        expect(result).toBeTruthy();
        expect(result.textContent).toContain('72141');
        expect(result.textContent).toContain('MRI spinal canal');
        expect(result.textContent).not.toContain('codeValue:');
        result.click();
        fixture.detectChanges();

        expect(fixture.componentInstance.values).toMatchObject({ codeValue: '72141', codeSystem: 'cpt' });
        expect(process.execute).not.toHaveBeenCalled();
        expect(continueButton.disabled).toBe(false);
        expect(continueButton.textContent).toContain('Continue');

        type(input, 'ct');
        fixture.detectChanges();
        expect(continueButton.disabled).toBe(true);
        expect(fixture.componentInstance.values['codeValue']).toBeUndefined();
    });

    it('ignores an older result after the user changes the search', async () => {
        const searches: Array<{ resolve: (value: unknown) => void; signal: AbortSignal }> = [];
        const querySource = vi.fn().mockImplementation((_source, options: { signal: AbortSignal }) =>
            new Promise(resolve => searches.push({ resolve, signal: options.signal })));
        const { fixture, input } = await render(querySource);

        type(input, 'mr');
        await vi.advanceTimersByTimeAsync(300);
        expect(searches).toHaveLength(1);
        type(input, 'mri');
        expect(searches[0].signal.aborted).toBe(true);
        await vi.advanceTimersByTimeAsync(300);
        expect(searches).toHaveLength(2);

        searches[1].resolve({ results: [{ codeValue: '73721', shortDescription: 'MRI knee', codeSystem: 'cpt' }] });
        await Promise.resolve();
        fixture.detectChanges();
        searches[0].resolve({ results: [{ codeValue: '72141', shortDescription: 'Old result', codeSystem: 'cpt' }] });
        await Promise.resolve();
        fixture.detectChanges();
        expect(fixture.nativeElement.textContent).toContain('73721');
        expect(fixture.nativeElement.textContent).not.toContain('Old result');
    });

    it('shows an empty-result message only after a completed search', async () => {
        const querySource = vi.fn().mockResolvedValue({ results: [], totalCount: 0, offset: 0, pageSize: 10 });
        const { fixture, input } = await render(querySource);
        type(input, 'zz');
        fixture.detectChanges();
        expect(fixture.nativeElement.textContent).not.toContain('No matching results.');
        await vi.advanceTimersByTimeAsync(300);
        fixture.detectChanges();
        expect(fixture.nativeElement.textContent).toContain('No matching results.');
    });

    it('supports arrow keys and Enter when choosing a suggestion', async () => {
        const { fixture, input, process } = await render();
        type(input, 'mri');
        await vi.advanceTimersByTimeAsync(300);
        fixture.detectChanges();

        input.dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowDown', bubbles: true }));
        fixture.detectChanges();
        expect(input.getAttribute('aria-activedescendant')).toBe('lookup-result-0');
        input.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true }));
        fixture.detectChanges();
        expect(fixture.componentInstance.values['codeValue']).toBe('72141');
        expect(process.execute).not.toHaveBeenCalled();
    });
});
