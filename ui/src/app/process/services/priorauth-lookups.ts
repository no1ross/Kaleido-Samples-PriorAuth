import { StepDefinition } from 'kaleido-client-js';

export interface PriorAuthLookup {
    serviceName: string;
    serviceVersion: string;
    source: string;
    view?: string;
    title: string;
    displayFields: string[];
    fields: Record<string, string>;
    group: string;
}

const member: PriorAuthLookup = {
    serviceName: 'member', serviceVersion: '1', source: 'MemberQueryContextSource',
    view: 'MemberSearchViewSource', title: 'Search members',
    displayFields: ['displayName', 'dateOfBirth', 'memberNumber', 'planName', 'effectiveDate'],
    fields: { memberId: 'memberId', memberEnrollmentId: 'memberEnrollmentId' }, group: 'member'
};

const lookups: Record<string, PriorAuthLookup> = {
    ValidateMemberStep: member,
    CaptureMemberStep: member,
    CaptureRequestedServiceStep: {
        serviceName: 'codeset', serviceVersion: '1', source: 'ProcedureCodeQueryContextSource',
        title: 'Search procedure codes', displayFields: ['codeValue', 'shortDescription', 'codeSystem'],
        fields: { codeValue: 'codeValue', codeSystem: 'codeSystem' }, group: 'procedure'
    }
};

export function lookupForStep(step: StepDefinition): PriorAuthLookup | null {
    const first = step.inputs?.find(input => input.valueSource?.lookup);
    const source = first?.valueSource?.lookup;
    if (source && first) {
        return {
            serviceName: source.service.name,
            serviceVersion: source.service.version,
            source: source.queryable,
            ...(source.view ? { view: source.view } : {}),
            title: first.displayName ?? first.id,
            displayFields: source.displayFields,
            fields: Object.fromEntries((step.inputs ?? [])
                .filter(input => input.valueSource?.lookup?.group === source.group)
                .map(input => [input.id, input.valueSource?.lookup?.valueField ?? input.id])),
            group: source.group
        };
    }
    return lookups[step.id] ?? null;
}
