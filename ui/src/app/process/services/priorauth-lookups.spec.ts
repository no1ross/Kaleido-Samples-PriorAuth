import { StepDefinition } from 'kaleido-client-js';

import { lookupForStep } from './priorauth-lookups';

describe('lookupForStep', () => {
    it('supplies explicit member and procedure searches when Direct Registry omits cross-service lookups', () => {
        const member = lookupForStep({ id: 'ValidateMemberStep', inputs: [
            { id: 'memberId' }, { id: 'memberEnrollmentId' }
        ] } as StepDefinition);
        const procedure = lookupForStep({ id: 'CaptureRequestedServiceStep', inputs: [
            { id: 'codeValue' }, { id: 'codeSystem' }
        ] } as StepDefinition);

        expect(member?.source).toBe('MemberQueryContextSource');
        expect(member?.view).toBe('MemberSearchViewSource');
        expect(member?.fields).toEqual({ memberId: 'memberId', memberEnrollmentId: 'memberEnrollmentId' });
        expect(procedure?.source).toBe('ProcedureCodeQueryContextSource');
        expect(procedure?.fields['codeSystem']).toBe('codeSystem');
    });

    it('uses published same-service lookup metadata for process-scoped providers', () => {
        const provider = lookupForStep({ id: 'CaptureRequestingProviderStep', inputs: [
            { id: 'providerId', valueSource: { lookup: {
                service: { name: 'radiology', version: '1' }, queryable: 'RequestingProviderSearchSource',
                valueField: 'providerId', displayFields: ['providerName'], group: 'provider'
            } } },
            { id: 'providerLocationId', valueSource: { lookup: {
                service: { name: 'radiology', version: '1' }, queryable: 'RequestingProviderSearchSource',
                valueField: 'providerLocationId', displayFields: ['locationName'], group: 'provider'
            } } }
        ] } as StepDefinition);

        expect(provider?.source).toBe('RequestingProviderSearchSource');
        expect(provider?.fields).toEqual({ providerId: 'providerId', providerLocationId: 'providerLocationId' });
    });
});
