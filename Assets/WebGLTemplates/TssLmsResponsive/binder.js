(() => {
  const origin = location.origin;
  const tabsRoot = document.querySelector("#tabs"), content = document.querySelector("#content");
  let data = null, active = 0;
  const names = ["Naming & Racks", "VLANs", "IP Plan", "Cable Schedule", "Circuit Letter", "Wireless", "Credentials"];
  const keys = ["namingAndRacks", "vlans", "ipPlan", "cableSchedule", "circuitLetter", "wireless", "credentials"];
  function resolve(text) {
    const n = data.network || {};
    const tokens = {ScenarioId:data.scenarioId,CircuitId:n.circuitId,WanProviderAddress:n.wanProviderAddress,WanCustomerAddress:n.wanCustomerAddress,ApManagementAddress:n.apManagementAddress,Ssid:n.ssid,WifiPassphrase:n.wifiPassphrase,WirelessChannel:n.wirelessChannel,ApAdminPassword:n.apAdminPassword,ReceptionVlanName:"Reception",ReceptionVlan:n.receptionVlan,ManagementVlan:n.managementVlan,NativeVlan:n.nativeVlan,DeadVlan:n.deadVlan,EnableSecret:n.enableSecret,ConsolePassword:n.consolePassword,VtyPassword:n.vtyPassword,Motd:n.motd};
    return String(text || "").replace(/\{([^}]+)\}/g, (_,key) => tokens[key] ?? "");
  }
  function addText(parent, tag, value, className) { const el=document.createElement(tag); el.textContent=value || ""; if(className)el.className=className; parent.append(el); return el; }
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
    if(active===1&&data.network){const card=addText(content,"div","","card");[["Management VLAN",data.network.managementVlan], ["Reception VLAN",data.network.receptionVlan], ["Data VLAN",data.network.dataVlan], ["Native VLAN",data.network.nativeVlan], ["Dead VLAN",data.network.deadVlan]].forEach(([k,v])=>{const row=document.createElement("div");row.className="row";addText(row,"span",k,"label");addText(row,"span",v);card.append(row);});}
  }
  window.addEventListener("message",event=>{if(event.origin!==origin||event.source!==window.opener)return;let value;try{value=JSON.parse(event.data)}catch{return}if(value.type!=="TSS_BINDER_DATA"||value.schema!=="tss-binder-v1")return;data=value;document.querySelector("#title").textContent=data.title||"Training Binder";document.querySelector("#scenario").textContent=data.scenarioId||"";active=0;render();});
  document.querySelector("#reopen").onclick=()=>{if(window.opener&&!window.opener.closed)window.opener.focus();};
  if(window.opener)window.opener.postMessage({type:"TSS_BINDER_READY"},origin);
})();
