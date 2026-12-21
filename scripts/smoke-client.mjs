import { KaleidoClient } from '../../Kaleido-Client-JS/dist/index.js';

const token = process.env.PRIORAUTH_SMOKE_TOKEN;
if (!token) throw new Error('A local smoke token must be supplied through the process environment.');

const client = new KaleidoClient({
  routing: {
    mode: 'direct',
    targets: [
      { serviceName: 'intake', serviceVersion: '1', origin: 'https://localhost:8085' },
      { serviceName: 'member', serviceVersion: '1', origin: 'https://localhost:8084' },
      { serviceName: 'codeset', serviceVersion: '1', origin: 'https://localhost:8082' },
      { serviceName: 'radiology', serviceVersion: '1', origin: 'https://localhost:8088' }
    ]
  },
  credentials: () => ({ authorization: `Bearer ${token}`, cacheScope: 'local-smoke' }),
  logger: { log() {} }
});

const catalog = await client.registry.get({ serviceName: 'intake', version: '1' });
if (catalog.value?.services[0]?.id.name !== 'intake') throw new Error('The client could not read Intake Registry V1.');
const intakeSteps = catalog.value.services[0].processes.flatMap(process => process.steps);
const memberField = intakeSteps.find(step => step.id === 'ValidateMemberStep')?.inputs?.find(input => input.id === 'memberId');
if (!memberField || !intakeSteps.find(step => step.id === 'CaptureRequestedServiceStep')?.inputs?.find(input => input.id === 'codeValue')) {
  throw new Error('The client did not receive the PriorAuth Process step inputs.');
}

const started = await client.process('intake', '1').executeStep('StartIntakeStep', {});
if (started.steps.find(step => step.stepName === 'StartIntakeStep')?.executionStatus !== 'completed') {
  throw new Error('The client did not start Intake.');
}
const state = await client.process('intake', '1').getState(started.processId);
if (state?.processId !== started.processId) throw new Error('The client could not read the process state.');

const procedures = await client.queryable('codeset', '1').querySource('ProcedureCodeQueryContextSource', {
  processId: started.processId,
  query: { page: { size: 5, offset: 0 } }
});
if (!procedures.results.length) throw new Error('The client could not query seeded procedure codes.');
const members = await client.queryable('member', '1').queryView(
  'MemberQueryContextSource', 'MemberSearchViewSource', {
    processId: started.processId,
    query: { page: { size: 100, offset: 0 } }
  }
);
if (!members.results.length) throw new Error('The client could not search seeded members.');

const handoffId = process.env.PRIORAUTH_HANDOFF_PROCESS_ID;
if (handoffId) {
  const dateOfService = new Date(Date.now() + 14 * 24 * 60 * 60 * 1000).toISOString().slice(0, 10);
  const member = members.results.find(result =>
    result.effectiveDate <= dateOfService && !result.terminationDate
  );
  if (!member) throw new Error('No member with active coverage was found.');
  const radiology = client.process('radiology', '1');
  const selected = { memberId: member.memberId, memberEnrollmentId: member.memberEnrollmentId, dateOfService };
  const validated = await radiology.executeStep('ValidateMemberStep', selected, { processId: handoffId });
  if (validated.steps.find(step => step.stepName === 'ValidateMemberStep')?.executionStatus !== 'completed') {
    throw new Error('The client could not validate the member on the handed-off process.');
  }
  const captured = await radiology.executeStep('CaptureMemberStep', selected, { processId: handoffId });
  if (captured.steps.find(step => step.stepName === 'CaptureMemberStep')?.executionStatus !== 'completed') {
    throw new Error('The client could not capture the member on the handed-off process.');
  }
  const providers = await client.queryable('radiology', '1').querySource('RequestingProviderSearchSource', {
    processId: handoffId,
    parameters: { processId: handoffId },
    query: { page: { size: 5, offset: 0 } }
  });
  if (!Array.isArray(providers.results)) throw new Error('The client could not query a process-scoped provider search.');
}
console.log('Kaleido-Client-JS live smoke passed: Registry V1 step schemas, keyed Intake start, state resume and correlated source/view searches.');
