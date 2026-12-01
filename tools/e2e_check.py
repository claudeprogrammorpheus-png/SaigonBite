# -*- coding: utf-8 -*-
"""
End-to-end check of the running app (http://localhost:5080) for every role, plus HTML snapshots for screenshots.
Uses the demo accounts from SeedData.cs. Run: python tools/e2e_check.py <snapshot-dir>
"""
import os, re, sys
import requests
from bs4 import BeautifulSoup

BASE = "http://localhost:5080"
OUT = sys.argv[1] if len(sys.argv) > 1 else "snapshots"
os.makedirs(OUT, exist_ok=True)
results = []


def check(name, ok, detail=""):
    name = f"E-{len(results) + 1:02d} {name}"  # IDs used in the RTM (section 3.5)
    results.append((name, ok, detail))
    print(("PASS " if ok else "FAIL ") + name + (f"  [{detail}]" if detail else ""))


def token(html):
    m = re.search(r'name="__RequestVerificationToken" type="hidden" value="([^"]+)"', html)
    return m.group(1) if m else ""


def text(html):
    """Visible page text (Razor HTML-encodes Vietnamese letters, so compare decoded text)."""
    return BeautifulSoup(html, "html.parser").get_text(" ", strip=True)


def msg(html):
    s = BeautifulSoup(html, "html.parser")
    a = s.select_one(".alert-success, .alert-danger")
    return a.get_text(" ", strip=True) if a else ""


class Client:
    def __init__(self, user=None, pwd=None):
        self.s = requests.Session()
        if user:
            html = self.s.get(BASE + "/Account/Login").text
            r = self.s.post(BASE + "/Account/Login", data={"UserName": user, "Password": pwd, "__RequestVerificationToken": token(html)})
            self.last = r.text

    def get(self, path):
        r = self.s.get(BASE + path)
        self.last = r.text
        return r

    def post(self, path, data, form_page=None):
        page = self.s.get(BASE + (form_page or path)).text
        data = dict(data, __RequestVerificationToken=token(page))
        r = self.s.post(BASE + path, data=data)
        self.last = r.text
        return r

    def snap(self, path, name):
        r = self.get(path)
        html = r.text.replace("<head>", f'<head><base href="{BASE}/">', 1)
        open(os.path.join(OUT, name + ".html"), "w", encoding="utf-8").write(html)
        return r


# ---------- Local customer: the worked example (S = 200,000) and a cancelled order ----------
local = Client("0901234567", "Customer@2026")
check("Local customer logs in and lands on hub selection", "Choose a hub" in local.last)
for item in (1, 1, 4, 9):
    local.post("/Order/AddToCart", {"hubId": 1, "menuItemId": item}, "/Order/Menu/1")
r = local.get("/Order/Checkout?locationKey=landmark")
check("Worked example: 3.02 km, Quiet Kitchen 20%, total 205,000", "205,000" in r.text and "3.02 km" in r.text)
local.snap("/Order/Checkout?locationKey=landmark", "03_checkout_local")
r = local.post("/Order/Place", {"paymentMethod": "MoMo", "locationKey": "landmark"}, "/Order/Checkout?locationKey=landmark")
main_id = int(re.search(r"/Order/Track/(\d+)", r.url).group(1))
check("Local customer places the 205,000 order with MoMo", "Order placed" in msg(r.text), f"order #{main_id}")
local.snap("/Order/Hubs", "01_hubs")
local.snap("/Order/Menu/1", "02_menu")
local.post("/Order/AddToCart", {"hubId": 1, "menuItemId": 2}, "/Order/Menu/1")
local.post("/Order/AddToCart", {"hubId": 1, "menuItemId": 7}, "/Order/Menu/1")
r = local.get("/Order/Checkout?locationKey=zoo")
check("Checkout shows a price breakdown", "Price breakdown" in r.text)
r = local.post("/Order/Place", {"paymentMethod": "VNPay", "locationKey": "zoo"}, "/Order/Checkout?locationKey=zoo")
m = re.search(r"/Order/Track/(\d+)", r.url)
cancel_id = int(m.group(1)) if m else None
check("Local customer places a VNPay order", cancel_id is not None, msg(r.text))
r = local.post(f"/Order/Cancel/{cancel_id}", {}, f"/Order/Track/{cancel_id}")
check("Customer cancels a Placed order; online payment refunded (BR16)", "Cancelled" in r.text and "Refunded" in r.text, msg(r.text))

# ---------- Order #80 through the kitchen ----------
kd1 = Client("kitchen.d1@saigonbite.test", "Kitchen@2026")
check("Kitchen Staff logs in to the kitchen board", "Kitchen board" in kd1.last)
r = kd1.post("/Kitchen/Move", {"id": main_id, "to": "Preparing"}, "/Kitchen")
check("BR15: Kitchen cannot jump Placed -> Preparing", "BR15" in msg(r.text), msg(r.text))
r = kd1.post("/Kitchen/Move", {"id": main_id, "to": "Cancelled"}, "/Kitchen")
check("BR16: Kitchen reject without a reason is refused", "BR16" in msg(r.text), msg(r.text))
for to in ["Confirmed", "Preparing"]:
    r = kd1.post("/Kitchen/Move", {"id": main_id, "to": to}, "/Kitchen")
check(f"Kitchen confirms and starts preparing order #{main_id}", "moved to Preparing" in msg(r.text), msg(r.text))
kd1.snap("/Kitchen", "06_kitchen")
r = kd1.post("/Kitchen/Move", {"id": main_id, "to": "Ready"}, "/Kitchen")
check(f"Kitchen marks order #{main_id} Ready", "moved to Ready" in msg(r.text), msg(r.text))
kbt = Client("kitchen.bt@saigonbite.test", "Kitchen@2026")
r = kbt.post("/Kitchen/Move", {"id": main_id, "to": "Confirmed"}, "/Kitchen")
check(f"BR15: Kitchen Staff of another hub cannot act on order #{main_id}", "BR15" in msg(r.text), msg(r.text))

# ---------- Shipper ----------
sh = Client("shipper1@saigonbite.test", "Shipper@2026")
r = sh.post("/Delivery/Move", {"id": main_id, "to": "OutForDelivery"}, "/Delivery")
check(f"Shipper accepts order #{main_id} (Ready -> Out for Delivery)", "Out for Delivery" in msg(r.text), msg(r.text))
sh.snap("/Delivery", "07_shipper")
r = sh.post("/Delivery/Move", {"id": main_id, "to": "Delivered"}, "/Delivery")
check(f"Shipper delivers order #{main_id} (online paid, no cash needed)", "moved to Delivered" in msg(r.text), msg(r.text))

# ---------- Foreign tourist with COD ----------
tour = Client("tourist@saigonbite.test", "Tourist@2026")
check("Foreign tourist logs in", "Choose a hub" in tour.last)
tour.post("/Order/AddToCart", {"hubId": 2, "menuItemId": 10}, "/Order/Menu/2")
tour.post("/Order/AddToCart", {"hubId": 2, "menuItemId": 10}, "/Order/Menu/2")
r = tour.get("/Order/Checkout?locationKey=rex")
check("Tourist checkout offers COD, Apple Pay, PayPal only (BR13)", 'value="ApplePay"' in r.text and 'value="MoMo" disabled' in r.text)
tour.snap("/Order/Checkout?locationKey=rex", "03_checkout_tourist")
r = tour.post("/Order/Place", {"paymentMethod": "MoMo", "locationKey": "rex"}, "/Order/Checkout?locationKey=rex")
check("BR13: tourist cannot pay with MoMo", "BR13" in msg(r.text), msg(r.text))
r = tour.post("/Order/Place", {"paymentMethod": "COD", "locationKey": "rex"}, "/Order/Checkout?locationKey=rex")
m = re.search(r"/Order/Track/(\d+)", r.url)
cod_id = int(m.group(1)) if m else None
check("Tourist places a COD order at Hub Binh Thanh", cod_id is not None, msg(r.text))
for to in ["Confirmed", "Preparing", "Ready"]:
    kbt.post("/Kitchen/Move", {"id": cod_id, "to": to}, "/Kitchen")
sh.post("/Delivery/Move", {"id": cod_id, "to": "OutForDelivery"}, "/Delivery")
r = sh.post("/Delivery/Move", {"id": cod_id, "to": "Delivered"}, "/Delivery")
check("BR14: COD cannot be Delivered before cash is confirmed", "BR14" in msg(r.text), msg(r.text))
r = sh.post("/Delivery/Move", {"id": cod_id, "to": "Delivered", "cashConfirmed": "true"}, "/Delivery")
check("Shipper confirms cash and delivers the COD order", "moved to Delivered" in msg(r.text), msg(r.text))
tour.snap(f"/Order/Track/{cod_id}", "05_tracking_cod")
local.snap(f"/Order/Track/{main_id}", "04_tracking")

# ---------- Hub protection ----------
r = local.get("/Order/Menu/3")
r = local.post("/Order/AddToCart", {"hubId": 3, "menuItemId": 4}, "/Order/Menu/3")
local.post("/Order/AddToCart", {"hubId": 3, "menuItemId": 4}, "/Order/Menu/3")
r = local.get("/Order/Checkout?locationKey=thaodien")
check("BR8: Hub Thu Duc at 95% load refuses new orders", "BR8" in r.text)

# ---------- Admin ----------
adm = Client("admin@saigonbite.test", "Admin@2026")
check("Admin logs in to the dashboard", "Admin Dashboard" in adm.last)
r = adm.post("/Admin/SetRain", {"on": "true"}, "/Admin")
check("Admin turns the heavy-rain flag on (BR5)", "ON" in msg(r.text), msg(r.text))
r = local.get("/Order/Checkout?locationKey=thaodien")  # cart at TD is blocked; use D1 cart instead
local.post("/Order/AddToCart", {"hubId": 1, "menuItemId": 1}, "/Order/Menu/1")
local.post("/Order/AddToCart", {"hubId": 1, "menuItemId": 1}, "/Order/Menu/1")
r = local.get("/Order/Checkout?locationKey=nguyenhue")
check("Rain flag adds R2 = 10,000 at checkout", "flag on" in r.text and "10,000" in r.text)
local.snap("/Order/Checkout?locationKey=nguyenhue", "03b_checkout_rain")
adm.post("/Admin/SetRain", {"on": "false"}, "/Admin")
adm.snap("/Admin", "08_admin_dashboard")
adm.snap("/Menu", "09_admin_menu")
r = adm.post("/Menu/EditItem", {"Id": 0, "BrandId": 1, "Name": "Phở đặc biệt", "Category": "Noodles", "Price": "0", "IsAvailable": "true"}, "/Menu/EditItem")
check("UC1: price 0 is rejected", "FR2" in msg(r.text), msg(r.text))
r = adm.post("/Menu/EditItem", {"Id": 0, "BrandId": 1, "Name": "Phở đặc biệt", "Category": "Noodles", "Price": "85000", "IsAvailable": "true"}, "/Menu/EditItem")
check("UC1: create a menu item", "saved" in msg(r.text), msg(r.text))
item_id = int(re.findall(r'name="id" value="(\d+)"', adm.get("/Menu?search=đặc").text)[0])
r = adm.post("/Menu/Availability", {"id": item_id, "available": "false"}, "/Menu")
check("UC1: set the item Unavailable (BR12)", "Unavailable" in msg(r.text), msg(r.text))
r = adm.post(f"/Menu/DeleteItem/{item_id}", {}, "/Menu")
check("UC1: soft-delete the item", "soft delete" in msg(r.text), msg(r.text))
adm.snap("/Hubs", "10_admin_hubs")
r = adm.post("/Hubs/Edit", {"Id": 0, "Name": "Hub Test", "Address": "1 Test St", "Latitude": "10.78", "Longitude": "106.70", "KitchenCapacity": "0", "brandIds": "1"}, "/Hubs/Edit")
check("UC2: capacity 0 is rejected", "BR8" in msg(r.text), msg(r.text))
r = adm.post("/Hubs/Edit", {"Id": 0, "Name": "Hub Test", "Address": "1 Test St", "Latitude": "10.78", "Longitude": "106.70", "KitchenCapacity": "5", "brandIds": "1"}, "/Hubs/Edit")
check("UC2: create a hub", "saved" in msg(r.text), msg(r.text))
r = adm.post("/Hubs/Delete/1", {}, "/Hubs")
check("UC2: a hub with active orders cannot be deleted", "active orders" in msg(r.text), msg(r.text))
hub_test = max(int(x) for x in re.findall(r"/Hubs/Delete/(\d+)", adm.get("/Hubs").text))
r = adm.post(f"/Hubs/Delete/{hub_test}", {}, "/Hubs")
check("UC2: soft-delete the new hub", "soft delete" in msg(r.text), msg(r.text))
adm.snap("/Vouchers", "11_admin_vouchers")
adm.snap("/Users", "12_admin_users")
adm.snap("/Reports/Revenue", "13_report_r1")
adm.snap("/Reports/HubUtilization", "14_report_r2")
r = local.get("/Reports/Revenue")
check("NFR4: a customer cannot open admin reports", "Access denied" in r.text)

# ---------- Registration with simulated OTP / email code ----------
reg = Client()
r = reg.post("/Account/RegisterLocal", {"FullName": "Trần Thị Mới", "Phone": "0212345678", "Password": "abcdefgh"}, "/Account/RegisterLocal")
check("BR18: phone starting 02 is rejected", "BR18" in msg(r.text), msg(r.text))
r = reg.post("/Account/RegisterLocal", {"FullName": "Trần Thị Mới", "Phone": "0389998877", "Password": "abcdefgh"}, "/Account/RegisterLocal")
code = re.search(r'your code is <b class="fs-5">(\d{6})</b>', r.text)
check("Local registration shows a simulated OTP", code is not None)
open(os.path.join(OUT, "15_verify.html"), "w", encoding="utf-8").write(r.text.replace("<head>", f'<head><base href="{BASE}/">', 1))
uid = re.search(r'name="id" value="([^"]+)"', r.text).group(1)
r = reg.post("/Account/Verify", {"id": uid, "code": code.group(1)}, f"/Account/Verify?id={uid}")
check("OTP verified; the new customer can log in", "verified" in msg(r.text), msg(r.text))
new = Client("0389998877", "abcdefgh")
check("New local customer logs in", "Choose a hub" in new.last)
r = reg.post("/Account/RegisterTourist", {"FullName": "Liam Wong", "PassportNo": "AB12", "Nationality": "Canada", "Email": "liam@example.com", "Password": "abcdefgh"}, "/Account/RegisterTourist")
check("BR18: passport with 4 characters is rejected", "BR18" in msg(r.text), msg(r.text))

# ---------- Supporting CRUD, roles and language (FR1, FR19, FR20, FR25, NFR3, NFR4) ----------
r = adm.post("/Menu/EditBrand", {"Id": 0, "Name": "Bếp Thử", "Category": "Test kitchen"}, "/Menu/EditBrand")
check("UC1: create a brand (FR1)", "Brand saved" in msg(r.text), msg(r.text))
brand_id = max(int(x) for x in re.findall(r"/Menu/DeleteBrand/(\d+)", adm.get("/Menu").text))
r = adm.post("/Menu/EditBrand", {"Id": brand_id, "Name": "Bếp Thử 2", "Category": "Test kitchen"}, f"/Menu/EditBrand/{brand_id}")
check("UC1: edit the brand (FR1)", "Brand saved" in msg(r.text) and "Bếp Thử 2" in text(adm.get("/Menu").text), msg(r.text))
r = adm.post(f"/Menu/DeleteBrand/{brand_id}", {}, "/Menu")
check("UC1: soft-delete the brand (FR1)", "soft delete" in msg(r.text) and "Bếp Thử 2" not in text(adm.get("/Menu").text), msg(r.text))
voucher = {"Id": 0, "Code": "E2ETEST", "Type": "Fixed", "Value": "0", "MinSubtotal": "50000",
           "ValidFrom": "2026-11-01", "ValidTo": "2026-12-31", "IsActive": "true"}
r = adm.post("/Vouchers/Edit", voucher, "/Vouchers/Edit")
check("FR20: voucher value 0 is rejected", "FR20" in msg(r.text), msg(r.text))
r = adm.post("/Vouchers/Edit", dict(voucher, Value="5000"), "/Vouchers/Edit")
check("FR20: create a FIXED voucher", "Voucher saved" in msg(r.text), msg(r.text))
row = [tr for tr in BeautifulSoup(adm.get("/Vouchers").text, "html.parser").select("tr") if "E2ETEST" in tr.get_text()][0]
vid = row.select_one('input[name="id"]')["value"]
r = adm.post("/Vouchers/SetActive", {"id": vid, "active": "false"}, "/Vouchers")
check("FR20: deactivate the voucher", "deactivated" in msg(r.text), msg(r.text))
row = [tr for tr in BeautifulSoup(adm.get("/Users").text, "html.parser").select("tr") if "0389998877" in tr.get_text()][0]
uid = row.select_one('input[name="id"]')["value"]
r = adm.post("/Users/SetActive", {"id": uid, "active": "false"}, "/Users")
check("FR25: Admin deactivates a customer account", "deactivated" in msg(r.text), msg(r.text))
blocked = Client("0389998877", "abcdefgh")
check("FR25: a deactivated account cannot log in", "deactivated" in blocked.last)
kd1 = Client("kitchen.d1@saigonbite.test", "Kitchen@2026")
check("NFR4: Kitchen Staff cannot open hub management", "Access denied" in kd1.get("/Hubs").text)
anon = Client()
r = anon.get("/Order/MyOrders")
check("NFR4: an anonymous visitor is sent to the login page", "/Account/Login" in r.url)
r = local.get(f"/Order/Track/{main_id}")
check("FR19: tracking page shows the status history", all(s in r.text for s in ("Placed", "Preparing", "Delivered")))
r = local.get("/Home/Language?lang=vi&returnUrl=/Order/Hubs")
check("NFR3: the Vietnamese toggle translates the page", "Chọn hub và đặt món" in text(r.text))
local.get("/Home/Language?lang=en&returnUrl=/Order/Hubs")


# ---------- Change Request (Week 5): ZaloPay for Local Customers ----------
local.post("/Order/AddToCart", {"hubId": 1, "menuItemId": 1}, "/Order/Menu/1")
local.post("/Order/AddToCart", {"hubId": 1, "menuItemId": 1}, "/Order/Menu/1")
r = local.get("/Order/Checkout?locationKey=nguyenhue")
check("CR: local checkout offers ZaloPay", 'value="ZaloPay"' in r.text and 'value="ZaloPay" disabled' not in r.text)
r = local.post("/Order/Place", {"paymentMethod": "ZaloPay", "locationKey": "nguyenhue"}, "/Order/Checkout?locationKey=nguyenhue")
check("CR: local customer pays with ZaloPay", "Order placed" in msg(r.text) and "ZaloPay" in r.text, msg(r.text))
tour.post("/Order/AddToCart", {"hubId": 2, "menuItemId": 10}, "/Order/Menu/2")
tour.post("/Order/AddToCart", {"hubId": 2, "menuItemId": 10}, "/Order/Menu/2")
r = tour.post("/Order/Place", {"paymentMethod": "ZaloPay", "locationKey": "rex"}, "/Order/Checkout?locationKey=rex")
check("CR: tourist cannot pay with ZaloPay (BR13)", "BR13" in msg(r.text), msg(r.text))

passed = sum(1 for _, ok, _ in results if ok)
print(f"\n{passed}/{len(results)} end-to-end checks passed")
with open(os.path.join(OUT, "e2e_results.txt"), "w", encoding="utf-8") as f:
    for n, ok, d in results:
        f.write(("PASS " if ok else "FAIL ") + n + (f"  [{d}]" if d else "") + "\n")
    f.write(f"{passed}/{len(results)} end-to-end checks passed\n")
