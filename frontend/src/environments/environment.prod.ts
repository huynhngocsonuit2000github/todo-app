import type { AppEnvironment } from './environment.model';

export type { AppEnvironment };

export const environment: AppEnvironment = {
  production: true,
  apiBaseUrl: '',
  useMockApi: false,
};
