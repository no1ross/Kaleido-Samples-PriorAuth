import { computed, inject, Injectable, signal } from '@angular/core';
import {
    KaleidoClientError, ProcessResult, ProcessStateSnapshot, RegistryDocument, StepDefinition
} from 'kaleido-client-js';

import { InformationRequest } from '../../kaleido/models/information-request';
import { PriorAuthKaleidoClient } from '../../kaleido/services/kaleido-client';

interface ActiveProcess {
    processId: string;
    serviceName: string;
    version: string;
    state: string;
    requiredStep: string | null;
    informationRequest: InformationRequest | null;
    availableSteps: string[];
    notice: { code: string; message: string } | null;
    lastResponse: unknown;
}

function informationRequest(value: unknown): InformationRequest | null {
    if (!value || typeof value !== 'object' || !('informationRequestId' in value) ||
        !('exchangeId' in value) || !('items' in value) || !Array.isArray(value.items)) {
        return null;
    }
    return value as InformationRequest;
}

@Injectable({ providedIn: 'root' })
export class ProcessCoordinator {
    private readonly kaleido = inject(PriorAuthKaleidoClient).client;
    readonly active = signal<ActiveProcess | null>(null);
    readonly registry = signal<RegistryDocument | null>(null);
    readonly pending = signal(false);
    readonly error = signal<string | null>(null);
    readonly nextSteps = computed(() => {
        const active = this.active();
        if (!active) return [];
        const names = active.requiredStep ? [active.requiredStep] : active.availableSteps;
        const steps = this.registry()?.services.find(service =>
            service.id.name === active.serviceName && service.id.version === active.version)?.processes
            .flatMap(process => process.steps) ?? [];
        return names.map(name => ({ name, definition: steps.find(step => step.id === name) ?? null }));
    });

    async start(): Promise<string> {
        this.clear();
        await this.execute('StartIntakeStep', {}, 'intake', '1');
        const id = this.active()?.processId;
        if (!id) throw new Error('The intake did not return a process ID.');
        return id;
    }

    async resume(processId: string, owner = 'intake', version = '1'): Promise<void> {
        this.pending.set(true);
        this.error.set(null);
        try {
            let state = await this.kaleido.process(owner, version).getState(processId);
            if (!state && owner === 'intake') {
                owner = 'radiology';
                state = await this.kaleido.process(owner, version).getState(processId);
            }
            if (!state) throw new Error('No process was found for this ID.');
            for (let hops = 0; state.targetProcessorName && hops < 4; hops++) {
                owner = state.targetProcessorName;
                version = state.targetProcessorVersion ?? '';
                if (!version) throw new Error('The handoff did not specify a target version.');
                state = await this.kaleido.process(owner, version).getState(processId);
                if (!state) throw new Error('The target processor has no matching process.');
            }
            if (state.targetProcessorName) throw new Error('The process handoff chain is too deep.');
            await this.update(state, owner, version);
        } catch (error) {
            this.fail(error);
            throw error;
        } finally {
            this.pending.set(false);
        }
    }

    async execute(stepName: string, input: unknown, serviceName?: string, version?: string): Promise<void> {
        if (this.pending()) return;
        const current = this.active();
        const owner = serviceName ?? current?.serviceName;
        const pinned = version ?? current?.version;
        if (!owner || !pinned) throw new Error('There is no active processor.');
        if (current && ![current.requiredStep ?? '', ...(current.requiredStep ? [] : current.availableSteps)].includes(stepName)) {
            throw new Error('This step is not currently available. Refresh the process state.');
        }
        this.pending.set(true);
        this.error.set(null);
        try {
            const result = await this.kaleido.process(owner, pinned)
                .executeStep(stepName, input, current ? { processId: current.processId } : {});
            const outcome = result.steps.find(step => step.stepName === stepName);
            if (outcome?.executionStatus !== 'completed') {
                const messages = [...(outcome?.businessMessages ?? []), ...(outcome?.runtimeMessages ?? [])];
                throw new Error(messages.map(message => message.message).join(' ') || 'The step was not completed.');
            }
            await this.accept(result, owner, pinned, outcome.response);
        } catch (error) {
            if (current && error instanceof KaleidoClientError &&
                error.errors.some(message => ['pro_idempotency_outcome_unknown', 'pro_outcome_pending_recovery'].includes(message.code))) {
                await this.resume(current.processId, current.serviceName, current.version);
            }
            this.fail(error);
            throw error;
        } finally {
            this.pending.set(false);
        }
    }

    clear(): void {
        this.active.set(null);
        this.registry.set(null);
        this.error.set(null);
    }

    private async accept(result: ProcessResult, source: string, version: string, lastResponse: unknown): Promise<void> {
        const owner = result.targetProcessorName ?? source;
        const pinned = result.targetProcessorName ? result.targetProcessorVersion : result.serviceVersion ?? version;
        if (!pinned) throw new Error('The handoff did not specify a target version.');
        if (!this.registry()?.services.some(service =>
            service.id.name === owner && service.id.version === pinned)) {
            await this.hydrate(owner, pinned);
        }
        this.active.set({
            processId: result.processId, serviceName: owner, version: pinned, state: result.state,
            requiredStep: result.requiredStep,
            informationRequest: informationRequest(result.requiredInformationRequest),
            availableSteps: result.availableSteps, notice: result.notice, lastResponse
        });
    }

    private async update(state: ProcessStateSnapshot, owner: string, version: string): Promise<void> {
        await this.hydrate(owner, version);
        this.active.set({
            processId: state.processId, serviceName: owner, version, state: state.state,
            requiredStep: state.requiredStep,
            informationRequest: informationRequest(state.requiredInformationRequest),
            availableSteps: state.availableSteps, notice: state.notice, lastResponse: null
        });
    }

    private async hydrate(owner: string, version: string): Promise<void> {
        const registry = await this.kaleido.registry.get({ serviceName: owner, version });
        if (!registry.value) throw new Error('The processor registry was not available.');
        this.registry.set(registry.value);
    }

    private fail(error: unknown): void {
        this.error.set(error instanceof KaleidoClientError
            ? error.errors.map(message => message.message).join(' ') || error.message
            : error instanceof Error ? error.message : 'The request could not be completed.');
    }

    step(name: string): StepDefinition | null {
        return this.nextSteps().find(item => item.name === name)?.definition ?? null;
    }
}
