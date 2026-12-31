log(ex('B'));await find(B,'nyumba');await B.getByRole('button',{name:'More options'}).click();await wait(500);await dlg(B).getByRole('button',{name:'History'}).click();await wait(1500);await shot(B,'hi1');
await A.getByText('Activity',{exact:true}).first().click();await wait(2000);await shot(A,'act1');
