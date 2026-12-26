import tkinter as tk
import unittest
import time
from studio import Studio
from guidance import number,HELP,mask_points
from lab import figures
from workspace import MODES
from reference import reference

class Guidance(unittest.TestCase):
    def setUp(self):
        self.w=tk.Tk()
        self.w.attributes("-alpha",0)
        self.errors=[]
        self.w.report_callback_exception=lambda t,e,b:self.errors.append(e)
        self.s=Studio(self.w)
        self.w.geometry("980x720")
        self.w.update()
        self.s.preview()
    def tearDown(self):
        for job in self.w.tk.call("after","info"):
            self.w.after_cancel(job)
        self.w.destroy()
        self.assertFalse(self.errors,self.errors)
    def test_cards(self):
        s=self.s
        b=s.badges["rate"]
        b.dot.event_generate("<Enter>")
        self.w.update()
        time.sleep(.3)
        self.w.update()
        self.assertIsNotNone(b.popup)
        b.dot.event_generate("<Leave>")
        self.assertIsNone(b.popup)
        b.pin()
        for value,kind in [("2","Invalid"),("20M","Check"),("8","Valid")]:
            s.vars["rate"].set(value)
            s.preview()
            self.assertEqual(b.kind,kind)
            self.assertIn(kind,b.header["text"])
            self.assertTrue(b.fixed)
        b.pin()
        self.assertIsNone(b.popup)
        self.assertEqual(s.analyzer.obw_badge.kind,"Calculated")
        s.vars["baud"].set("8M")
        s.preview()
        self.assertEqual(s.badges["baud"].kind,"Invalid")
        self.assertEqual(str(s.start["state"]),"disabled")
        for key,var in s.vars.items():
            self.assertIn(key,HELP)
    def test_measures(self):
        s=self.s
        self.assertEqual(number("lo","915M"),915)
        self.assertEqual(number("baud","500k"),500)
        self.assertAlmostEqual(number("rise","2.5u"),2.5)
        s.vars["baud"].set("500k")
        s.preview()
        self.assertIn("675",s.summary())
        self.assertIn("EVM",s.summary())
        s.advanced.update(mask="-500,-40;0,0;500,-40",obw=95.)
        s.preview()
        s.reference_trace(True)
        s.find_peak(False)
        s.find_peak(True)
        self.assertTrue(s.analyzer.marks)
        s.add_panel("Spectrum")
        s.calculations()
        s.chain()
        s.library()
        s.theme()
        self.w.update()
        s.theme()
        s.undo(False)
        s.undo(True)
        self.assertEqual(s.vars["baud"].get(),"500k")
        for mode in MODES:
            self.assertGreater(len(reference(mode)),60)
        with self.assertRaises(ValueError):
            mask_points("5,3;1,2")

