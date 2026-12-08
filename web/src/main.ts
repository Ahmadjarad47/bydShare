import { bootstrapApplication } from '@angular/platform-browser';
import { appConfig } from './app/app.config';
import { App } from './app/app';

// Proves the modern bundle is executing at all: index.html redirects to the legacy client only if this never runs.
(window as unknown as { __bydStarted?: boolean }).__bydStarted = true;

bootstrapApplication(App, appConfig)
  .then(() => {
    (window as unknown as { __bydBooted?: boolean }).__bydBooted = true; // diagnostics only
  })
  .catch((err) => console.error(err));
