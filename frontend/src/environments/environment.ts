export interface AppEnvironment {
  production: boolean;
  apiBaseUrl: string;
  useMockApi: boolean;
}

export const environment: AppEnvironment = {
  production: false,
  apiBaseUrl: '',
  useMockApi: false,
};
