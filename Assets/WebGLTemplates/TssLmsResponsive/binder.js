(() => {
  const origin = location.origin;
  const tabsRoot = document.querySelector("#tabs"), content = document.querySelector("#content");
  let data = null, active = 0;
  const names = ["Naming & Racks", "VLANs", "IP Plan", "Cable Schedule", "Circuit Letter", "Wireless", "Credentials"];
  const keys = ["namingAndRacks", "vlans", "ipPlan", "cableSchedule", "circuitLetter", "wireless", "credentials"];
  function resolve(text) {
    const n = data.network || {};
    const tokens = {ScenarioId:data.scenarioId,CircuitId:n.circuitId,WanProviderAddress:n.wanProviderAddress,WanCustomerAddress:n.wanCustomerAddress,ApManagementAddress:n.apManagementAddress,Ssid:n.ssid,WifiPassphrase:n.wifiPassphrase,WirelessChannel:n.wirelessChannel,ApAdminPassword:n.apAdminPassword,ReceptionVlanName:n.receptionVlanName,ReceptionVlan:n.receptionVlan,ManagementVlanName:n.managementVlanName,ManagementVlan:n.managementVlan,DataVlanName:n.dataVlanName,DataVlan:n.dataVlan,NativeVlanName:n.nativeVlanName,NativeVlan:n.nativeVlan,DeadVlanName:n.deadVlanName,DeadVlan:n.deadVlan,EnableSecret:n.enableSecret,ConsolePassword:n.consolePassword,VtyPassword:n.vtyPassword,Motd:n.motd};
    return String(text || "").replace(/\{([^}]+)\}/g, (_,key) => tokens[key] ?? "");
  }
  function addText(parent, tag, value, className) { const el=document.createElement(tag); el.textContent=value || ""; if(className)el.className=className; parent.append(el); return el; }
  function addTable(parent, headings, rows) {
    if (!rows.length) return;
    const table=document.createElement("table"), head=table.createTHead().insertRow(), body=table.createTBody();
    headings.forEach(value=>addText(head,"th",value));
    rows.forEach(values=>{const row=body.insertRow();values.forEach(value=>addText(row,"td",value));});
    parent.append(table);
  }
  function renderNaming() {
    addText(content,"h3","Rack assignments");
    addTable(content,["Rack","Slot","Device","Assigned name","Placement guidance"],(data.namingRows||[]).map(x=>[x.rackId,x.slot,x.device,x.assignedName,x.rationale]));
  }
  function renderIpPlan() {
    const n=data.network;
    if(!n)return;
    addText(content,"h3","Addressing plan");
    addTable(content,["Network","VLAN","Subnet","Gateway","Router interface"],[
      [n.managementVlanName,n.managementVlan,n.managementNetwork+".0/24",n.managementNetwork+".1","Fa0/0."+n.managementVlan],
      [n.receptionVlanName,n.receptionVlan,n.receptionNetwork+".0/24",n.receptionNetwork+".1","Fa0/0."+n.receptionVlan],
      [n.dataVlanName,n.dataVlan,n.dataNetwork+".0/24",n.dataNetwork+".1","Fa0/0."+n.dataVlan]
    ]);
    addText(content,"h3",data.binder?.ipPlan?.hostAddressesHeading||"Host addresses");
    const hosts=(n.hostAddresses||[]).map(x=>[x.name,x.vlan,x.address,x.mask,x.gateway,x.switchport]);
    addTable(content,["Host","VLAN","Address","Mask","Gateway","Switch port"],hosts);
    addText(content,"h3","Wireless management and test client");
    addTable(content,["Device","Address","Assignment"],[["AP-1",n.apManagementAddress,"Static"],["TestLaptop",n.testLaptopAddress,"DHCP"]]);
  }
  function renderCableSchedule() {
    addText(content,"h3","Cable schedule");
    addTable(content,["From","Port","To","Port","Cable type"],(data.cableSchedule||[]).map(x=>[x.fromEndpoint,x.fromPort,x.toEndpoint,x.toPort,x.cableType]));
  }
  function render() {
    tabsRoot.replaceChildren(); content.replaceChildren();
    keys.forEach((key,i)=>{const b=addText(tabsRoot,"button",names[i],"tab"+(active===i?" active":""));b.onclick=()=>{active=i;render()};});
    const binder=data.binder?.[keys[active]];
    addText(content,"h2",binder?.sectionTitle || names[active]);
    if(binder?.scenarioHeading)addText(content,"h3",resolve(binder.scenarioHeading));
    if(binder?.intro)addText(content,"div",resolve(binder.intro),"card");
    if(binder?.paragraph)addText(content,"div",resolve(binder.paragraph),"card");
    if(binder?.introParagraph)addText(content,"div",resolve(binder.introParagraph),"card");
    if(binder?.rows?.length){const card=addText(content,"div","","card");binder.rows.forEach(row=>{const line=document.createElement("div");line.className="row";addText(line,"span",resolve(row.label),"label");addText(line,"span",resolve(row.value));card.append(line);});}
    if(binder?.endingParagraph)addText(content,"div",resolve(binder.endingParagraph),"card");
    if(binder?.note)addText(content,"div",resolve(binder.note),"card");
    if(active===0)renderNaming();
    if(active===1&&data.network){const n=data.network,card=addText(content,"div","","card");[[n.managementVlanName,n.managementVlan], [n.receptionVlanName,n.receptionVlan], [n.dataVlanName,n.dataVlan], [n.nativeVlanName,n.nativeVlan], [n.deadVlanName,n.deadVlan]].forEach(([k,v])=>{const row=document.createElement("div");row.className="row";addText(row,"span",k,"label");addText(row,"span",v);card.append(row);});}
    if(active===1&&data.network&&!binder?.endingParagraph){const n=data.network;addText(content,"div",`Trunk (Fa0/1 on both switches): 802.1Q, allow VLANs ${n.managementVlan}, ${n.receptionVlan}, ${n.dataVlan}; native VLAN ${n.nativeVlan}. Set unused ports to access VLAN ${n.deadVlan} and shut them down.`,"card");}
    if(active===2)renderIpPlan();
    if(active===3)renderCableSchedule();
  }
  window.addEventListener("message",event=>{if(event.origin!==origin||event.source!==window.opener)return;let value;try{value=JSON.parse(event.data)}catch{return}if(value.type!=="TSS_BINDER_DATA"||value.schema!=="tss-binder-v1")return;data=value;document.querySelector("#title").textContent=data.title||"Training Binder";document.querySelector("#scenario").textContent=data.scenarioId||"";active=0;render();});
  document.querySelector("#reopen").onclick=()=>{if(window.opener&&!window.opener.closed)window.opener.focus();};
  if(window.opener)window.opener.postMessage({type:"TSS_BINDER_READY"},origin);
})();
