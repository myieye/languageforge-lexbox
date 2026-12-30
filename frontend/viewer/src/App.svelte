<script lang="ts">
  import {TooltipProvider} from '$lib/components/ui/tooltip';
  import {setupGlobalErrorHandlers} from '$lib/errors/global-errors';
  import {ModeWatcher} from 'mode-watcher';
  import {Router} from 'svelte-routing';
  import NotificationOutlet from './lib/notifications/NotificationOutlet.svelte';
  import AppRoutes from './AppRoutes.svelte';
  import {startView} from '$lib/first-start/start-view.svelte';
  import {whatsNew} from '$lib/whats-new/whats-new.svelte';

  setupGlobalErrorHandlers();
  void whatsNew.load();
  void startView.load();
</script>

<ModeWatcher />


<TooltipProvider delayDuration={300}>
  <div class="app">
    <Router>
      <AppRoutes />
    </Router>
    <NotificationOutlet/>
  </div>
</TooltipProvider>
