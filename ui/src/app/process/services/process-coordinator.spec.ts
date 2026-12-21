import { TestBed } from '@angular/core/testing';
import { describe, expect, it, vi } from 'vitest';

import { PriorAuthKaleidoClient } from '../../kaleido/services/kaleido-client';
import { ProcessCoordinator } from './process-coordinator';

const processId = 'e3333333-3333-4333-8333-333333333333';
const catalog = (service: string) => ({
    value: {
        services: [{ id: { name: service, version: '1' }, processes: [{
            steps: [
                { id: 'CaptureMriInfoStep', displayName: 'MRI questions' },
                { id: 'ValidateMemberStep', displayName: 'Validate member' }
            ]
        }] }]
    }
});

function setup() {
    const executeStep = vi.fn().mockResolvedValue({
        processId, serviceVersion: '1', state: 'awaitingStepSelection', requiredStep: null,
        requiredInformationRequest: null, targetProcessorName: null, targetProcessorVersion: null,
        availableSteps: ['ValidateMemberStep'], notice: null,
        steps: [{ stepName: 'StartIntakeStep', executionStatus: 'completed', response: null }]
    });
    const getState = vi.fn();
    const registry = { get: vi.fn().mockImplementation(async (options: { serviceName: string }) => catalog(options.serviceName)) };
    TestBed.configureTestingModule({
        providers: [ProcessCoordinator, {
            provide: PriorAuthKaleidoClient,
            useValue: { client: { process: () => ({ executeStep, getState }), registry } }
        }]
    });
    return { coordinator: TestBed.inject(ProcessCoordinator), executeStep, getState, registry };
}

describe('ProcessCoordinator', () => {
    it('starts Intake and offers only process-returned next steps', async () => {
        const { coordinator } = setup();
        expect(await coordinator.start()).toBe(processId);
        expect(coordinator.nextSteps().map(step => step.name)).toEqual(['ValidateMemberStep']);
        await expect(coordinator.execute('CaptureMriInfoStep', {})).rejects.toThrow('not currently available');
    });

    it('reuses same-processor descriptions until an explicit state refresh', async () => {
        const { coordinator, executeStep, getState, registry } = setup();
        await coordinator.start();
        executeStep.mockResolvedValueOnce({
            processId, serviceVersion: '1', state: 'awaitingStepSelection', requiredStep: null,
            requiredInformationRequest: null, targetProcessorName: null, targetProcessorVersion: null,
            availableSteps: ['ValidateMemberStep'], notice: null,
            steps: [{ stepName: 'ValidateMemberStep', executionStatus: 'completed', response: null }]
        });
        await coordinator.execute('ValidateMemberStep', {});
        expect(registry.get).toHaveBeenCalledTimes(1);
        getState.mockResolvedValueOnce({
            processId, serviceVersion: '1', state: 'awaitingStepSelection', requiredStep: null,
            requiredInformationRequest: null, targetProcessorName: null, targetProcessorVersion: null,
            availableSteps: ['ValidateMemberStep'], notice: null, steps: []
        });
        await coordinator.resume(processId);
        expect(registry.get).toHaveBeenCalledTimes(2);
    });

    it('resumes a process begun directly in Radiology when Intake has no state', async () => {
        const { coordinator, getState } = setup();
        getState.mockResolvedValueOnce(null).mockResolvedValueOnce({
            processId, serviceVersion: '1', state: 'awaitingStepSelection',
            requiredStep: null, requiredInformationRequest: null, targetProcessorName: null,
            targetProcessorVersion: null, availableSteps: ['ValidateMemberStep'], notice: null, steps: []
        });
        await coordinator.resume(processId);
        expect(coordinator.active()?.serviceName).toBe('radiology');
    });

    it('pins the target version and the required information after a handoff', async () => {
        const { coordinator, executeStep, registry } = setup();
        executeStep.mockResolvedValueOnce({
            processId, serviceVersion: '1', state: 'handOff', requiredStep: 'CaptureMriInfoStep',
            requiredInformationRequest: { informationRequestId: 'mri', exchangeId: 'round-1', items: [] },
            targetProcessorName: 'radiology', targetProcessorVersion: '1',
            availableSteps: [], notice: null,
            steps: [{ stepName: 'StartIntakeStep', executionStatus: 'completed', response: null }]
        });
        await coordinator.start();
        expect(coordinator.active()?.serviceName).toBe('radiology');
        expect(coordinator.active()?.informationRequest?.exchangeId).toBe('round-1');
        expect(coordinator.nextSteps().map(step => step.name)).toEqual(['CaptureMriInfoStep']);
        expect(registry.get).toHaveBeenCalledWith({ serviceName: 'radiology', version: '1' });
    });
});
