// Synchronously loads all agent modules using document.write
// (safe during initial head parse when this script runs from index.html).

(function () {
    'use strict';
    var base = '_content/MudBlazorCrmApp.Shared.Blazor/js/agent/';
    var modules = [
        '01-AgentCore.js',
        '02-AgentRisk.js',
        '03-AgentSnapshot.js',
        '04-AgentFields.js',
        '05-AgentActions.js',
        '06-AgentGrid.js',
        '07-AgentNav.js',
        '08-AgentFilters.js',
        '09-AgentFileUpload.js',
        '10-AgentVoice.js',
        '11-AgentUI.js',
        '12-AgentState.js',
        '99-AgentBoot.js'
    ];
    for (var i = 0; i < modules.length; i++) {
        document.write('<script src="' + base + modules[i] + '"><\/script>');
    }
})();
