await C.getByRole('button',{name:'Merge entries'}).click();await wait(2500);log(await toasts(C));await shot(C,'g3');await find(C,'mto');await wait(500);log(await list());
await find(C,'jiwe');log(await list());await put(C,inp(C,'lexemeForm',0),'jiwe0');await C.keyboard.press('Tab');await wait(900);await shot(C,'g4');log(await list(),await toasts(C));
